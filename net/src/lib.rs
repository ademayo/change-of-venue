//! cov-net: P2P show broadcast + chat for Change of Venue over iroh.
//!
//! Host (performer) streams the "Music" bus audio to every connected viewer
//! over an iroh (QUIC, hole-punched, relay-fallback) connection; viewers send
//! mic audio and chat back; the host rebroadcasts voice to the other viewers.
//! LAN discovery of shows rides on swarm-discovery (mDNS).
//!
//! The C ABI is a polling model: Godot polls events, sources and audio every
//! frame. No callbacks cross the FFI boundary.

mod opus_codec;

use std::{
    collections::{HashMap, VecDeque},
    net::IpAddr,
    sync::{Arc, Mutex as StdMutex, OnceLock},
};

use data_encoding::BASE64;
use iroh::{endpoint::presets, Endpoint, EndpointAddr, EndpointId};
use tokio::{sync::mpsc, task::JoinHandle};

const ALPN: &[u8] = b"change-of-venue/1";
const SERVICE: &str = "cov-show";
const RING_MAX: usize = 48000 * 10; // ~10s of f32 mono frames
const CHAT_MAX: usize = 512;

const KIND_SHOW_AUDIO: u8 = 1;
const KIND_VOICE: u8 = 2;
const KIND_CHAT: u8 = 3;
const KIND_META: u8 = 4;
const KIND_SHOW_OPUS: u8 = 5;
const KIND_VOICE_OPUS: u8 = 6;
const KIND_POSITION: u8 = 7;
/// Hearing radius in metres; voice packets are not relayed beyond this distance.
const HEAR_RADIUS: f32 = 20.0;

#[derive(Clone, Copy, PartialEq)]
pub enum Role {
    Host,
    Viewer,
}

fn push_event(events: &StdMutex<VecDeque<String>>, ev: String) {
    let mut q = events.lock().unwrap();
    if q.len() > 256 {
        q.pop_front();
    }
    q.push_back(ev);
}

#[derive(Clone)]
struct Source {
    peer: EndpointId,
    rate: u32,
    ring: Arc<StdMutex<VecDeque<f32>>>,
}

struct Inner {
    ep: Endpoint,
    my_id: EndpointId,
    role: Role,
    // one outbound mpsc per connected peer; writer tasks drain into the stream
    conns: StdMutex<HashMap<EndpointId, mpsc::UnboundedSender<Vec<u8>>>>,
    sources: StdMutex<Vec<Source>>,
    decoders: StdMutex<HashMap<EndpointId, opus_codec::Decoder>>,
    opus_enc: StdMutex<Option<opus_codec::Encoder>>,
    events: Arc<StdMutex<VecDeque<String>>>,
    // viewer: what we're listening to
    show: StdMutex<Option<String>>,
    // host: our own display name for meta; viewer: our name sent with chat/voice
    name: StdMutex<String>,
    positions: StdMutex<HashMap<EndpointId, (f32, f32, f32)>>,
}

impl Inner {
    fn fan_out(&self, frame: &[u8], skip: Option<EndpointId>) {
        let conns = self.conns.lock().unwrap();
        for (id, tx) in conns.iter() {
            if Some(*id) == skip {
                continue;
            }
            let _ = tx.send(frame.to_vec());
        }
    }

    fn source(&self, peer: EndpointId, rate: u32) -> Source {
        let mut sources = self.sources.lock().unwrap();
        if let Some(s) = sources.iter().find(|s| s.peer == peer) {
            return s.clone();
        }
        let s = Source {
            peer,
            rate,
            ring: Arc::new(StdMutex::new(VecDeque::with_capacity(48000))),
        };
        sources.push(s.clone());
        s
    }

    fn ring_push(src: &Source, samples: &[f32]) {
        let mut ring = src.ring.lock().unwrap();
        ring.extend(samples.iter().copied());
        while ring.len() > RING_MAX {
            ring.pop_front();
        }
    }

    fn remove_source(&self, peer: EndpointId) {
        self.sources.lock().unwrap().retain(|s| s.peer != peer);
    }
}

fn frame(kind: u8, payload: &[u8]) -> Vec<u8> {
    let mut f = Vec::with_capacity(payload.len() + 6);
    f.push(kind);
    f.extend_from_slice(&(payload.len() as u32).to_be_bytes());
    f.extend_from_slice(payload);
    f
}

fn voice_frame(sender: &EndpointId, rate: u32, samples: &[f32]) -> Vec<u8> {
    let mut p = Vec::with_capacity(36 + samples.len() * 4);
    p.extend_from_slice(sender.as_bytes());
    p.extend_from_slice(&rate.to_be_bytes());
    for s in samples {
        p.extend_from_slice(&s.to_le_bytes());
    }
    frame(KIND_VOICE, &p)
}

fn chat_frame(sender: &EndpointId, name: &str, text: &str) -> Vec<u8> {
    let mut p = Vec::with_capacity(32 + name.len() + text.len() + 2);
    p.extend_from_slice(sender.as_bytes());
    p.push(name.len() as u8);
    p.extend_from_slice(name.as_bytes());
    p.extend_from_slice(text.as_bytes());
    frame(KIND_CHAT, &p)
}

fn meta_payload(name: &str, host: &EndpointId, rate: u32) -> Vec<u8> {
    serde_json::json!({ "name": name, "host": host.to_string(), "rate": rate })
        .to_string()
        .into_bytes()
}

/// Reads length-prefixed frames off a stream until EOF.
async fn read_frames(
    mut recv: iroh::endpoint::RecvStream,
    mut on_frame: impl FnMut(u8, Vec<u8>),
) {
    let mut hdr = [0u8; 5];
    loop {
        if recv.read_exact(&mut hdr).await.is_err() {
            return;
        }
        let kind = hdr[0];
        let len = u32::from_be_bytes([hdr[1], hdr[2], hdr[3], hdr[4]]) as usize;
        let mut payload = vec![0u8; len];
        if recv.read_exact(&mut payload).await.is_err() {
            return;
        }
        on_frame(kind, payload);
    }
}

/// Task that writes queued frames to a stream until the channel closes.
async fn write_task(mut tx: mpsc::UnboundedReceiver<Vec<u8>>, mut send: iroh::endpoint::SendStream) {
    while let Some(f) = tx.recv().await {
        if send.write_all(&f).await.is_err() {
            return;
        }
    }
    let _ = send.finish();
}

pub struct Session {
    rt: tokio::runtime::Runtime,
    inner: Arc<Inner>,
    _tasks: StdMutex<Vec<JoinHandle<()>>>,
    discovery: StdMutex<Option<swarm_discovery::DropGuard>>,
    role: Role,
}

impl Session {
    fn new(role: Role, name: &str) -> Result<Session, String> {
        let rt = tokio::runtime::Builder::new_multi_thread()
            .enable_all()
            .build()
            .map_err(|e| e.to_string())?;
        let ep = rt.block_on(async {
            Endpoint::builder(presets::N0)
                .alpns(vec![ALPN.to_vec()])
                .bind()
                .await
        })
        .map_err(|e| e.to_string())?;
        let my_id = ep.id();
        let inner = Arc::new(Inner {
            ep,
            my_id,
            role,
            conns: StdMutex::new(HashMap::new()),
            sources: StdMutex::new(Vec::new()),
            decoders: StdMutex::new(HashMap::new()),
            opus_enc: StdMutex::new(None),
            positions: StdMutex::new(HashMap::new()),
            events: Arc::new(StdMutex::new(VecDeque::new())),
            show: StdMutex::new(None),
            name: StdMutex::new(name.to_string()),
        });
        Ok(Session {
            rt,
            inner,
            _tasks: StdMutex::new(Vec::new()),
            discovery: StdMutex::new(None),
            role,
        })
    }

    fn spawn(&self, h: JoinHandle<()>) {
        self._tasks.lock().unwrap().push(h);
    }

    pub fn host(name: &str) -> Result<Session, String> {
        let s = Session::new(Role::Host, name)?;
        // accept loop
        let inner = s.inner.clone();
        let h = s.rt.spawn(async move {
            loop {
                let Some(incoming) = inner.ep.accept().await else { break };
                let Ok(conn) = incoming.await else { continue };
                // handle in the accept loop's runtime context
                let inner = inner.clone();
                tokio::spawn(async move {
                    // reuse the session's per-conn setup inline
                    Session::setup_conn(&inner, conn).await;
                });
            }
        });
        s.spawn(h);
        // LAN announce
        s.announce();
        Ok(s)
    }

    // per-conn setup shared by host accept and viewer join
    async fn setup_conn(inner: &Arc<Inner>, conn: iroh::endpoint::Connection) {
        let remote = conn.remote_id();
        let (tx, rx) = mpsc::unbounded_channel::<Vec<u8>>();
        inner.conns.lock().unwrap().insert(remote, tx);
        // writer: open our outbound stream first so the peer sees data
        let (mut send, _) = match conn.open_bi().await {
            Ok(p) => p,
            Err(_) => {
                inner.conns.lock().unwrap().remove(&remote);
                return;
            }
        };
        let meta = meta_payload(&inner.name.lock().unwrap().clone(), &inner.my_id, audio_rate());
        if send.write_all(&frame(KIND_META, &meta)).await.is_err() {
            inner.conns.lock().unwrap().remove(&remote);
            return;
        }
        let writer = tokio::spawn(write_task(rx, send));

        // reader: everything the peer sends back (voice, chat)
        let inner_rd = inner.clone();
        let conn_rd = conn.clone();
        let rd = tokio::spawn(async move {
            loop {
                let Ok((_, recv)) = conn_rd.accept_bi().await else { break };
                let inner = inner_rd.clone();
                tokio::spawn(async move {
                    read_frames(recv, move |kind, payload| {
                        Session::on_frame(&inner, remote, kind, payload);
                    })
                    .await;
                });
            }
        });

        push_event(
            &inner.events,
            serde_json::json!({"type":"peer_joined","peer":remote.to_string()}).to_string(),
        );
        let inner_w = inner.clone();
        let conn_w = conn.clone();
        tokio::spawn(async move {
            conn_w.closed().await;
            inner_w.conns.lock().unwrap().remove(&remote);
            inner_w.remove_source(remote);
            writer.abort();
            rd.abort();
            push_event(
                &inner_w.events,
                serde_json::json!({"type":"peer_left","peer":remote.to_string()}).to_string(),
            );
        });
    }

    fn on_frame(inner: &Arc<Inner>, remote: EndpointId, kind: u8, payload: Vec<u8>) {
        match kind {
            KIND_SHOW_AUDIO if payload.len() > 4 => {
                let rate = u32::from_be_bytes([payload[0], payload[1], payload[2], payload[3]]);
                let samples: Vec<f32> = payload[4..]
                    .chunks_exact(4)
                    .map(|b| f32::from_le_bytes([b[0], b[1], b[2], b[3]]))
                    .collect();
                let src = inner.source(remote, rate);
                Inner::ring_push(&src, &samples);
            }
            KIND_SHOW_OPUS if payload.len() > 8 => {
                let rate = u32::from_be_bytes([payload[0], payload[1], payload[2], payload[3]]);
                let seq = u32::from_be_bytes([payload[4], payload[5], payload[6], payload[7]]);
                let mut decoders = inner.decoders.lock().unwrap();
                let decoder = decoders.entry(remote).or_insert_with(|| {
                    opus_codec::Decoder::new().unwrap_or_else(|_| panic!("opus decoder"))
                });
                decoder.feed(seq, &payload[8..]);
                // Drain decoder ring into the source ring buffer
                let src = inner.source(remote, rate);
                let mut ring = src.ring.lock().unwrap();
                let available: Vec<f32> = decoder.ring.drain(..).collect();
                ring.extend(available);
                while ring.len() > RING_MAX {
                    ring.pop_front();
                }
            }
            KIND_VOICE if payload.len() > 36 => {
                let rate = u32::from_be_bytes([payload[32], payload[33], payload[34], payload[35]]);
                let samples: Vec<f32> = payload[36..]
                    .chunks_exact(4)
                    .map(|b| f32::from_le_bytes([b[0], b[1], b[2], b[3]]))
                    .collect();
                let speaker = if inner.role == Role::Host {
                    remote
                } else {
                    let mut id = [0u8; 32];
                    id.copy_from_slice(&payload[..32]);
                    match EndpointId::from_bytes(&id) {
                        Ok(id) => id,
                        Err(_) => return,
                    }
                };
                let src = inner.source(speaker, rate);
                Inner::ring_push(&src, &samples);
                if inner.role == Role::Host {
                    // Distance-gated relay: skip recipients outside hearing radius
                    let pos = inner.positions.lock().unwrap();
                    let speaker_pos = pos.get(&speaker);
                    let conns = inner.conns.lock().unwrap();
                    for (id, tx) in conns.iter() {
                        if *id == remote { continue; }
                        if let Some((sx, sy, sz)) = speaker_pos {
                            if let Some((rx, ry, rz)) = pos.get(id) {
                                let dx = sx - rx;
                                let dy = sy - ry;
                                let dz = sz - rz;
                                if dx * dx + dy * dy + dz * dz > HEAR_RADIUS * HEAR_RADIUS {
                                    continue;
                                }
                            }
                        }
                        let _ = tx.send(frame(KIND_VOICE, &payload));
                    }
                }
            }
            KIND_CHAT if payload.len() > 33 => {
                let nlen = payload[32] as usize;
                if payload.len() < 33 + nlen {
                    return;
                }
                let speaker = if inner.role == Role::Host {
                    remote
                } else {
                    let mut id = [0u8; 32];
                    id.copy_from_slice(&payload[..32]);
                    match EndpointId::from_bytes(&id) {
                        Ok(id) => id,
                        Err(_) => return,
                    }
                };
                let name = String::from_utf8_lossy(&payload[33..33 + nlen]).to_string();
                let text = String::from_utf8_lossy(&payload[33 + nlen..]).to_string();
                push_event(
                    &inner.events,
                    serde_json::json!({"type":"chat","peer":speaker.to_string(),"name":name,"text":text}).to_string(),
                );
                if inner.role == Role::Host {
                    inner.fan_out(&frame(KIND_CHAT, &payload), Some(remote));
                }
            }
            KIND_POSITION if payload.len() >= 12 => {
                let x = f32::from_le_bytes([payload[0], payload[1], payload[2], payload[3]]);
                let y = f32::from_le_bytes([payload[4], payload[5], payload[6], payload[7]]);
                let z = f32::from_le_bytes([payload[8], payload[9], payload[10], payload[11]]);
                inner.positions.lock().unwrap().insert(remote, (x, y, z));
                // Relay position to other peers
                if inner.role == Role::Host {
                    inner.fan_out(&frame(KIND_POSITION, &payload), Some(remote));
                }
            }
            KIND_META if inner.role == Role::Viewer => {
                if let Ok(v) = serde_json::from_slice::<serde_json::Value>(&payload) {
                    let mut show = inner.show.lock().unwrap();
                    *show = v.get("name").and_then(|n| n.as_str()).map(|s| s.to_string());
                }
                push_event(
                    &inner.events,
                    serde_json::json!({"type":"joined","info":String::from_utf8_lossy(&payload)}).to_string(),
                );
            }
            _ => {}
        }
    }

    fn announce(&self) {
        let addr = self.inner.ep.addr();
        let ips: Vec<IpAddr> = addr
            .ip_addrs()
            .filter_map(|sa| (!sa.ip().is_unspecified()).then_some(sa.ip()))
            .collect();
        if ips.is_empty() {
            return;
        }
        let port = addr.ip_addrs().next().map(|sa| sa.port()).unwrap_or(0);
        let ticket = self.ticket();
        let attrs = [
            ("ticket".to_string(), Some(ticket)),
            ("name".to_string(), Some(self.inner.name.lock().unwrap().clone())),
        ];
        let disc = swarm_discovery::Discoverer::new_interactive(
            SERVICE.to_string(),
            self.inner.my_id.to_string(),
        )
        .with_addrs(port, ips)
        .with_txt_attributes(attrs)
        .ok()
        .map(|d| d.with_callback(|_, _| {}))
        .and_then(|d| d.spawn(self.rt.handle()).ok());
        *self.discovery.lock().unwrap() = disc;
    }

    pub fn browse(&self) {
        if self.discovery.lock().unwrap().is_some() {
            return;
        }
        let events = self.inner.events.clone();
        let known = Arc::new(StdMutex::new(HashMap::<String, (String, String)>::new()));
        let cb = move |peer_id: &str, peer: &swarm_discovery::Peer| {
            if peer.addrs().is_empty() {
                if known.lock().unwrap().remove(peer_id).is_some() {
                    push_event(
                        &events,
                        serde_json::json!({"type":"show_lost","peer":peer_id}).to_string(),
                    );
                }
                return;
            }
            if let (Some(Some(ticket)), Some(Some(name))) = (
                peer.txt_attribute("ticket"),
                peer.txt_attribute("name"),
            ) {
                if known
                    .lock()
                    .unwrap()
                    .insert(peer_id.to_string(), (name.to_string(), ticket.to_string()))
                    .is_none()
                {
                    push_event(
                        &events,
                        serde_json::json!({"type":"show_found","peer":peer_id,"name":name,"ticket":ticket}).to_string(),
                    );
                }
            }
        };
        let disc = swarm_discovery::Discoverer::new_interactive(
            SERVICE.to_string(),
            self.inner.my_id.to_string(),
        )
        .with_callback(cb)
        .spawn(self.rt.handle())
        .ok();
        *self.discovery.lock().unwrap() = disc;
    }

    pub fn join(ticket: &str, name: &str) -> Result<Session, String> {
        let s = Session::viewer(name)?;
        s.join_ticket(ticket)?;
        Ok(s)
    }

    /// A viewer session that has not joined a show yet (used for browsing).
    pub fn viewer(name: &str) -> Result<Session, String> {
        Session::new(Role::Viewer, name)
    }

    pub fn join_ticket(&self, ticket: &str) -> Result<(), String> {
        let addr: EndpointAddr = serde_json::from_str(
            &String::from_utf8(BASE64.decode(ticket.trim().as_bytes()).map_err(|e| e.to_string())?)
                .map_err(|e| e.to_string())?,
        )
        .map_err(|e| e.to_string())?;
        let inner = self.inner.clone();
        let (tx_done, mut rx_done) = mpsc::unbounded_channel::<Result<(), String>>();
        let h = self.rt.spawn(async move {
            let res = match inner.ep.connect(addr, ALPN).await {
                Ok(conn) => {
                    Session::setup_conn(&inner, conn).await;
                    Ok(())
                }
                Err(e) => Err(e.to_string()),
            };
            let _ = tx_done.send(res);
        });
        self.spawn(h);
        // block until connected (connect timeout handled by iroh's own timeouts)
        match self.rt.block_on(async { rx_done.recv().await }) {
            Some(Ok(())) => Ok(()),
            Some(Err(e)) => Err(e),
            None => Err("connect task died".into()),
        }
    }

    pub fn ticket(&self) -> String {
        let addr = self.inner.ep.addr();
        // make sure the relay URL is present before handing the ticket out
        let addr = if addr.relay_urls().next().is_none() {
            let ep = self.inner.ep.clone();
            let a = self.rt.block_on(async move {
                let _ = tokio::time::timeout(std::time::Duration::from_secs(10), ep.online()).await;
                ep.addr()
            });
            a
        } else {
            addr
        };
        BASE64.encode(serde_json::to_string(&addr).unwrap().as_bytes())
    }

    pub fn push_show_audio(&self, samples: &[f32], _rate: u32) {
        let mut enc = self.inner.opus_enc.lock().unwrap();
        if enc.is_none() {
            *enc = Some(match opus_codec::Encoder::new() {
                Ok(e) => e,
                Err(_) => return,
            });
        }
        let enc = enc.as_mut().unwrap();
        let packets = enc.push(samples);
        let _ = enc;
        for (seq, opus_data) in packets {
            let mut payload = Vec::with_capacity(8 + opus_data.len());
            payload.extend_from_slice(&_rate.to_be_bytes());
            payload.extend_from_slice(&seq.to_be_bytes());
            payload.extend_from_slice(&opus_data);
            self.inner.fan_out(&frame(KIND_SHOW_OPUS, &payload), None);
        }
    }

    pub fn push_voice(&self, samples: &[f32], rate: u32) {
        self.inner
            .fan_out(&voice_frame(&self.inner.my_id, rate, samples), None);
        // hear ourselves is not wanted; skip local ring
    }

    pub fn push_position(&self, x: f32, y: f32, z: f32) {
        let mut p = Vec::with_capacity(12);
        p.extend_from_slice(&x.to_le_bytes());
        p.extend_from_slice(&y.to_le_bytes());
        p.extend_from_slice(&z.to_le_bytes());
        self.inner.fan_out(&frame(KIND_POSITION, &p), None);
        self.inner.positions.lock().unwrap().insert(self.inner.my_id, (x, y, z));
    }

    pub fn peer_position(&self, slot: usize) -> Option<(f32, f32, f32)> {
        let peer = self.inner.sources.lock().unwrap().get(slot)?.peer;
        self.inner.positions.lock().unwrap().get(&peer).copied()
    }

    pub fn send_chat(&self, text: &str) {
        let text = text.chars().take(CHAT_MAX).collect::<String>();
        let f = chat_frame(&self.inner.my_id, &self.inner.name.lock().unwrap().clone(), &text);
        push_event(
            &self.inner.events,
            serde_json::json!({"type":"chat","peer":self.inner.my_id.to_string(),"name":self.inner.name.lock().unwrap().clone(),"text":text}).to_string(),
        );
        self.inner.fan_out(&f, None);
    }

    pub fn poll_event(&self) -> Option<String> {
        self.inner.events.lock().unwrap().pop_front()
    }

    pub fn source_count(&self) -> usize {
        self.inner.sources.lock().unwrap().len()
    }

    pub fn source_info(&self, slot: usize) -> Option<(String, u32)> {
        self.inner
            .sources
            .lock()
            .unwrap()
            .get(slot)
            .map(|s| (s.peer.to_string(), s.rate))
    }

    pub fn pop_audio(&self, slot: usize, out: &mut Vec<f32>, max: usize) -> usize {
        let src = match self.inner.sources.lock().unwrap().get(slot) {
            Some(s) => s.clone(),
            None => return 0,
        };
        let mut ring = src.ring.lock().unwrap();
        let n = ring.len().min(max);
        for _ in 0..n {
            out.push(ring.pop_front().unwrap());
        }
        n
    }

    pub fn status(&self) -> String {
        let sources: Vec<serde_json::Value> = self
            .inner
            .sources
            .lock()
            .unwrap()
            .iter()
            .map(|s| serde_json::json!({"peer": s.peer.to_string(), "rate": s.rate, "buffered": s.ring.lock().unwrap().len()}))
            .collect();
        serde_json::json!({
            "role": if self.role == Role::Host { "host" } else { "viewer" },
            "me": self.inner.my_id.to_string(),
            "peers": self.inner.conns.lock().unwrap().len(),
            "show": self.inner.show.lock().unwrap().clone(),
            "sources": sources,
        })
        .to_string()
    }
}

fn audio_rate() -> u32 {
    // replaced by cov_net_set_rate from the engine; 48k is Godot's default mix rate
    RATE.get().copied().unwrap_or(48000)
}

static RATE: OnceLock<u32> = OnceLock::new();

// ---- C ABI ---------------------------------------------------------------

use std::ffi::{c_char, CStr};

static SESSION: OnceLock<StdMutex<Option<Arc<Session>>>> = OnceLock::new();

fn session() -> Option<Arc<Session>> {
    SESSION
        .get_or_init(|| StdMutex::new(None))
        .lock()
        .unwrap()
        .clone()
}

fn set_session(s: Option<Arc<Session>>) {
    *SESSION
        .get_or_init(|| StdMutex::new(None))
        .lock()
        .unwrap() = s;
}

unsafe fn cstr(p: *const c_char) -> String {
    if p.is_null() {
        String::new()
    } else {
        CStr::from_ptr(p).to_string_lossy().trim().to_string()
    }
}

/// Returns the ticket (caller must cov_net_free it), or null on error.
#[no_mangle]
pub unsafe extern "C" fn cov_net_host(name: *const c_char) -> *mut c_char {
    let s = match Session::host(&cstr(name)) {
        Ok(s) => Arc::new(s),
        Err(_) => return std::ptr::null_mut(),
    };
    let ticket = s.ticket();
    set_session(Some(s));
    CStringToFree(ticket)
}

#[no_mangle]
pub unsafe extern "C" fn cov_net_join(ticket: *const c_char, name: *const c_char) -> i32 {
    match Session::join(&cstr(ticket), &cstr(name)) {
        Ok(s) => {
            set_session(Some(Arc::new(s)));
            0
        }
        Err(_) => -1
    }
}

#[no_mangle]
pub unsafe extern "C" fn cov_net_leave() {
    set_session(None);
}

#[no_mangle]
pub unsafe extern "C" fn cov_net_set_rate(rate: u32) {
    let _ = RATE.set(rate);
}

/// Copies the next event JSON into buf (truncating); returns bytes written.
#[no_mangle]
pub unsafe extern "C" fn cov_net_poll_event(buf: *mut c_char, cap: usize) -> usize {
    let Some(s) = session() else { return 0 };
    let Some(ev) = s.poll_event() else { return 0 };
    write_cstr(buf, cap, &ev)
}

/// Copies status JSON into buf; returns bytes written.
#[no_mangle]
pub unsafe extern "C" fn cov_net_status(buf: *mut c_char, cap: usize) -> usize {
    let Some(s) = session() else { return 0 };
    write_cstr(buf, cap, &s.status())
}

#[no_mangle]
pub unsafe extern "C" fn cov_net_source_count() -> i32 {
    session().map(|s| s.source_count()).unwrap_or(0) as i32
}

/// Writes the slot's peer id and rate ("hex|rate") into buf; returns bytes written.
#[no_mangle]
pub unsafe extern "C" fn cov_net_source_info(slot: i32, buf: *mut c_char, cap: usize) -> usize {
    let Some(s) = session() else { return 0 };
    let Some((peer, rate)) = s.source_info(slot.max(0) as usize) else { return 0 };
    write_cstr(buf, cap, &format!("{peer}|{rate}"))
}

/// Pops up to max frames of f32 audio into out; returns frames written.
#[no_mangle]
pub unsafe extern "C" fn cov_net_pop_audio(slot: i32, out: *mut f32, max: usize) -> usize {
    let Some(s) = session() else { return 0 };
    if slot < 0 || out.is_null() {
        return 0;
    }
    let mut v = Vec::with_capacity(max);
    let n = s.pop_audio(slot as usize, &mut v, max);
    if n > 0 {
        std::ptr::copy_nonoverlapping(v.as_ptr(), out, n);
    }
    n
}

/// Show audio (host Music bus). samples is f32 frames of len.
#[no_mangle]
pub unsafe extern "C" fn cov_net_push_audio(samples: *const f32, len: usize) -> i32 {
    let Some(s) = session() else { return -1 };
    if samples.is_null() || len == 0 {
        return 0;
    }
    let v = std::slice::from_raw_parts(samples, len);
    s.push_show_audio(v, audio_rate());
    0
}

/// Voice audio (mic, any role). samples is f32 frames of len at rate.
#[no_mangle]
pub unsafe extern "C" fn cov_net_push_voice(samples: *const f32, len: usize, rate: u32) -> i32 {
    let Some(s) = session() else { return -1 };
    if samples.is_null() || len == 0 {
        return 0;
    }
    let v = std::slice::from_raw_parts(samples, len);
    s.push_voice(v, rate);
    0
}

#[no_mangle]
pub unsafe extern "C" fn cov_net_send_chat(text: *const c_char) -> i32 {
    let Some(s) = session() else { return -1 };
    s.send_chat(&cstr(text));
    0
}

#[no_mangle]
pub unsafe extern "C" fn cov_net_push_position(x: f32, y: f32, z: f32) -> i32 {
    let Some(s) = session() else { return -1 };
    s.push_position(x, y, z);
    0
}

/// Writes peer position as 3 f32s into out; returns 1 on success, 0 if unknown.
#[no_mangle]
pub unsafe extern "C" fn cov_net_peer_position(slot: i32, out: *mut f32) -> i32 {
    let Some(s) = session() else { return 0 };
    if slot < 0 || out.is_null() { return 0 }
    let Some((x, y, z)) = s.peer_position(slot as usize) else { return 0 };
    std::ptr::write(out, x);
    std::ptr::write(out.add(1), y);
    std::ptr::write(out.add(2), z);
    1
}

#[no_mangle]
pub unsafe extern "C" fn cov_net_discover(enable: i32) -> i32 {
    let Some(s) = session() else { return -1 };
    if enable != 0 {
        s.browse();
    } else {
        *s.discovery.lock().unwrap() = None;
    }
    0
}

/// Frees anything returned by cov_net_host.
#[no_mangle]
pub unsafe extern "C" fn cov_net_free(p: *mut c_char) {
    if !p.is_null() {
        drop(std::ffi::CString::from_raw(p));
    }
}

unsafe fn write_cstr(buf: *mut c_char, cap: usize, s: &str) -> usize {
    if buf.is_null() || cap == 0 {
        return 0;
    }
    let bytes = s.as_bytes();
    let n = bytes.len().min(cap - 1);
    std::ptr::copy_nonoverlapping(bytes.as_ptr() as *const c_char, buf, n);
    *buf.add(n) = 0;
    n
}

fn CStringToFree(s: String) -> *mut c_char {
    std::ffi::CString::new(s).unwrap().into_raw()
}

// ---- tests ----------------------------------------------------------------

#[cfg(test)]
mod tests {
    use super::*;

    fn wait_for_source(s: &Session, ms: u64) -> Option<usize> {
        for _ in 0..(ms / 50) {
            if s.source_count() > 0 {
                return Some(0);
            }
            std::thread::sleep(std::time::Duration::from_millis(50));
        }
        None
    }

    #[test]
    fn loopback_stream_and_chat() {
        let host = Session::host("test show").unwrap();
        let ticket = host.ticket();
        let viewer = Session::join(&ticket, "viewer").unwrap();

        // wait for the viewer to show up as a peer on the host
        let mut joined = false;
        for _ in 0..100 {
            if host.inner.conns.lock().unwrap().len() == 1 {
                joined = true;
                break;
            }
            std::thread::sleep(std::time::Duration::from_millis(50));
        }
        assert!(joined, "viewer never connected to host");

        // host streams show audio; viewer must receive it from the host's source
        // Opus encodes in 960-sample frames, so push multiples of 960
        let samples: Vec<f32> = (0..960).map(|i| (i as f32) / 960.0).collect();
        for _ in 0..3 {
            host.push_show_audio(&samples, 48000);
        }
        let slot = wait_for_source(&viewer, 5000).expect("no audio source on viewer");
        let (peer, rate) = viewer.source_info(slot).unwrap();
        assert_eq!(peer, host.inner.my_id.to_string());
        assert_eq!(rate, 48000);
        let expected = 960 * 3;
        let mut got = Vec::with_capacity(expected);
        for _ in 0..40 {
            let remaining = expected - got.len();
            viewer.pop_audio(slot, &mut got, remaining);
            if got.len() >= expected {
                break;
            }
            std::thread::sleep(std::time::Duration::from_millis(25));
        }
        assert_eq!(got.len(), expected, "expected all 3 Opus frames");

        // chat round trip
        viewer.send_chat("hello from the crowd");
        let mut chat = false;
        for _ in 0..100 {
            while let Some(ev) = host.poll_event() {
                if ev.contains("chat") && ev.contains("hello from the crowd") {
                    chat = true;
                }
            }
            if chat {
                break;
            }
            std::thread::sleep(std::time::Duration::from_millis(50));
        }
        assert!(chat, "host never saw viewer chat");
    }
}
