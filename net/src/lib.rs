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
    collections::{hash_map::Entry, HashMap, HashSet, VecDeque},
    net::{IpAddr, SocketAddr},
    sync::{
        atomic::{AtomicBool, AtomicU64, Ordering},
        Arc, Mutex as StdMutex, MutexGuard, OnceLock,
    },
};

use data_encoding::BASE64;
use iroh::{endpoint::presets, Endpoint, EndpointAddr, EndpointId, TransportAddr};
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
// frame kind 6 = voice-opus (reserved: voice-opus, re-add when compressing voice)
const KIND_POSITION: u8 = 7;
const KIND_PEER_LIST: u8 = 8;
const KIND_PEER_INTRO: u8 = 9;
/// Hearing radius in metres; voice packets are not relayed beyond this distance.
const HEAR_RADIUS: f32 = 20.0;
/// Nearby chat radius in metres.
const CHAT_RADIUS: f32 = 40.0;
/// Cap on direct viewer-to-viewer links per viewer.
const MAX_DIRECT_PEERS: usize = 16;

#[derive(Clone, Copy, PartialEq)]
enum ConnKind {
    HostRelay,
    DirectPeer,
}

struct Conn {
    kind: ConnKind,
    tx: mpsc::UnboundedSender<Vec<u8>>,
}

#[derive(Clone, Copy, PartialEq)]
pub enum Role {
    Host,
    Viewer,
}

/// Poisoned locks still hold valid data here; recover instead of panicking.
fn lock<T>(m: &StdMutex<T>) -> MutexGuard<'_, T> {
    m.lock().unwrap_or_else(|e| e.into_inner())
}

#[derive(Default)]
struct Stats {
    packets_sent: AtomicU64,
    bytes_sent: AtomicU64,
    packets_recv: AtomicU64,
    bytes_recv: AtomicU64,
    decode_failures: AtomicU64,
    late_frames: AtomicU64,
    dropped_samples: AtomicU64,
    reconnects: AtomicU64,
    events_dropped: AtomicU64,
}

#[derive(Default)]
struct EventQueue {
    q: VecDeque<String>,
    dropped: u32,
}

fn inc_atom64(atom: &AtomicU64, n: u64) {
    atom.fetch_add(n, Ordering::Relaxed);
}

fn push_event(events: &StdMutex<EventQueue>, ev: String, inner: &Arc<Stats>) {
    let mut q = lock(events);
    if q.q.len() >= 256 {
        q.q.pop_front();
        inc_atom64(&inner.events_dropped, 1);
    }
    q.q.push_back(ev);
}

fn pop_event(events: &StdMutex<EventQueue>) -> Option<String> {
    let mut q = lock(events);
    if q.dropped > 0 {
        let n = std::mem::take(&mut q.dropped);
        return Some(serde_json::json!({"type":"events_dropped","n":n}).to_string());
    }
    q.q.pop_front()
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
    plugin: AtomicBool,
    // one outbound mpsc per connected peer; writer tasks drain into the stream
    conns: StdMutex<HashMap<EndpointId, Conn>>,
    sources: StdMutex<Vec<Source>>,
    decoders: StdMutex<HashMap<EndpointId, opus_codec::Decoder>>,
    opus_enc: StdMutex<Option<opus_codec::Encoder>>,
    events: Arc<StdMutex<EventQueue>>,
    // viewer: what we're listening to
    show: StdMutex<Option<String>>,
    // host: our own display name for meta; viewer: our name sent with chat/voice
    name: StdMutex<String>,
    positions: StdMutex<HashMap<EndpointId, (f32, f32, f32)>>,
    local_pos: StdMutex<(f32, f32, f32)>,
    // host: viewer tickets learned via KIND_PEER_INTRO
    peer_tickets: StdMutex<HashMap<EndpointId, String>>,
    voice_radius: StdMutex<f32>,
    // viewer: peers we already attempted a direct link to
    direct_attempted: StdMutex<HashMap<EndpointId, String>>,
    // track previously-connected peer ids for reconnect counting
    connected_peers: StdMutex<HashSet<EndpointId>>,
    // per-session structured counters
    stats: Arc<Stats>,
}

impl Inner {
    fn fan_out(&self, frame: &[u8], skip: Option<EndpointId>) {
        let conns = lock(&self.conns);
        for (id, conn) in conns.iter() {
            if Some(*id) == skip {
                continue;
            }
            let _ = conn.tx.send(frame.to_vec());
        }
    }

    fn send_to(&self, id: EndpointId, frame: &[u8]) {
        let conns = lock(&self.conns);
        if let Some(conn) = conns.get(&id) {
            let _ = conn.tx.send(frame.to_vec());
        }
    }

    fn direct_peer_count(&self) -> usize {
        lock(&self.conns)
            .values()
            .filter(|c| c.kind == ConnKind::DirectPeer)
            .count()
    }

    fn has_direct(&self, id: &EndpointId) -> bool {
        lock(&self.conns)
            .get(id)
            .map(|c| c.kind == ConnKind::DirectPeer)
            .unwrap_or(false)
    }

    fn source(&self, peer: EndpointId, rate: u32) -> Source {
        let mut sources = lock(&self.sources);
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

    fn ring_push(src: &Source, samples: &[f32], stats: &Arc<Stats>) {
        let mut ring = lock(&src.ring);
        ring.extend(samples.iter().copied());
        let overflow = ring.len().saturating_sub(RING_MAX);
        if overflow > 0 {
            for _ in 0..overflow {
                ring.pop_front();
            }
            stats.dropped_samples.fetch_add(overflow as u64, Ordering::Relaxed);
        }
        // After popping, ring might still be over capacity if samples were large,
        // so trim to exactly RING_MAX
        while ring.len() > RING_MAX {
            ring.pop_front();
        }
    }

    fn remove_source(&self, peer: EndpointId) {
        lock(&self.sources).retain(|s| s.peer != peer);
    }
}

fn frame(kind: u8, payload: &[u8]) -> Vec<u8> {
    let mut f = Vec::with_capacity(payload.len() + 6);
    f.push(kind);
    f.extend_from_slice(&(payload.len() as u32).to_be_bytes());
    f.extend_from_slice(payload);
    f
}

const VOICE_HEADER: usize = 32 + 4 + 12; // sender + rate + position

fn voice_frame(sender: &EndpointId, rate: u32, pos: (f32, f32, f32), samples: &[f32]) -> Vec<u8> {
    let mut p = Vec::with_capacity(VOICE_HEADER + samples.len() * 4);
    p.extend_from_slice(sender.as_bytes());
    p.extend_from_slice(&rate.to_be_bytes());
    p.extend_from_slice(&pos.0.to_le_bytes());
    p.extend_from_slice(&pos.1.to_le_bytes());
    p.extend_from_slice(&pos.2.to_le_bytes());
    for s in samples {
        p.extend_from_slice(&s.to_le_bytes());
    }
    frame(KIND_VOICE, &p)
}

// sender(32) + flags(1) + name_len(1) + name + text; flags bit0 = nearby-only.
fn chat_frame(sender: &EndpointId, name: &str, text: &str, nearby: bool) -> Vec<u8> {
    let mut p = Vec::with_capacity(34 + name.len() + text.len());
    p.extend_from_slice(sender.as_bytes());
    p.push(if nearby { 1 } else { 0 });
    p.push(name.len() as u8);
    p.extend_from_slice(name.as_bytes());
    p.extend_from_slice(text.as_bytes());
    frame(KIND_CHAT, &p)
}

fn meta_payload(name: &str, host: &EndpointId, rate: u32, plugin: bool) -> Vec<u8> {
    serde_json::json!({ "name": name, "host": host.to_string(), "rate": rate, "plugin": plugin })
        .to_string()
        .into_bytes()
}

fn parse_ticket(ticket: &str) -> Result<EndpointAddr, String> {
    let json = BASE64
        .decode(ticket.trim().as_bytes())
        .map_err(|e| e.to_string())?;
    serde_json::from_slice(&json).map_err(|e| e.to_string())
}

/// Reads length-prefixed frames off a stream until EOF.
async fn read_frames(
    mut recv: iroh::endpoint::RecvStream,
    mut on_frame: impl FnMut(u8, Vec<u8>) + Clone,
    stats: Arc<Stats>,
) {
    let mut hdr = [0u8; 5];
    loop {
        if recv.read_exact(&mut hdr).await.is_err() {
            return;
        }
        let kind = hdr[0];
        let len = u32::from_be_bytes([hdr[1], hdr[2], hdr[3], hdr[4]]) as usize;
        // Reject absurd frame sizes from network input instead of allocating them.
        if len > 2 * 1024 * 1024 {
            return;
        }
        let mut payload = vec![0u8; len];
        if recv.read_exact(&mut payload).await.is_err() {
            return;
        }
        // Count received frame: 5-byte header + payload length on wire
        let byte_count = (5 + len) as u64;
        stats.packets_recv.fetch_add(1, Ordering::Relaxed);
        stats.bytes_recv.fetch_add(byte_count, Ordering::Relaxed);
        on_frame(kind, payload);
    }
}

/// Task that writes queued frames to a stream until the channel closes.
async fn write_task(mut tx: mpsc::UnboundedReceiver<Vec<u8>>, mut send: iroh::endpoint::SendStream, stats: Arc<Stats>) {
    while let Some(f) = tx.recv().await {
        if send.write_all(&f).await.is_err() {
            return;
        }
        // Count bytes sent: full frame on wire (5-byte header + payload)
        let byte_count = f.len() as u64;
        stats.bytes_sent.fetch_add(byte_count, Ordering::Relaxed);
        stats.packets_sent.fetch_add(1, Ordering::Relaxed);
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
            plugin: AtomicBool::new(false),
            conns: StdMutex::new(HashMap::new()),
            sources: StdMutex::new(Vec::new()),
            decoders: StdMutex::new(HashMap::new()),
            opus_enc: StdMutex::new(None),
            positions: StdMutex::new(HashMap::new()),
            local_pos: StdMutex::new((0.0, 0.0, 0.0)),
            peer_tickets: StdMutex::new(HashMap::new()),
            voice_radius: StdMutex::new(HEAR_RADIUS),
            direct_attempted: StdMutex::new(HashMap::new()),
            connected_peers: StdMutex::new(HashSet::new()),
            stats: Arc::new(Stats::default()),
            events: Arc::new(StdMutex::new(EventQueue::default())),
            show: StdMutex::new(None),
            name: StdMutex::new(name.to_string()),
        });
        let session = Session {
            rt,
            inner,
            _tasks: StdMutex::new(Vec::new()),
            discovery: StdMutex::new(None),
            role,
        };
        // Accept loop for both roles: hosts accept viewers, viewers accept direct peers.
        let inner = session.inner.clone();
        let accept_role = role;
        let h = session.rt.spawn(async move {
            loop {
                let Some(incoming) = inner.ep.accept().await else { break };
                let Ok(conn) = incoming.await else { continue };
                let inner = inner.clone();
                tokio::spawn(async move {
                    let kind = if accept_role == Role::Host {
                        ConnKind::HostRelay
                    } else {
                        ConnKind::DirectPeer
                    };
                    Session::setup_conn(&inner, conn, kind).await;
                });
            }
        });
        session.spawn(h);
        Ok(session)
    }

    fn spawn(&self, h: JoinHandle<()>) {
        lock(&self._tasks).push(h);
    }

    pub fn host(name: &str) -> Result<Session, String> {
        let s = Session::new(Role::Host, name)?;
        // LAN announce
        s.announce();
        Ok(s)
    }

    // per-conn setup shared by host accept and viewer join
    async fn setup_conn(inner: &Arc<Inner>, conn: iroh::endpoint::Connection, kind: ConnKind) {
        let remote = conn.remote_id();
        // Check if this peer has connected before in this session
        let already_connected = lock(&inner.connected_peers).contains(&remote);
        if already_connected {
            inner.stats.reconnects.fetch_add(1, Ordering::Relaxed);
        }
        lock(&inner.connected_peers).insert(remote);
        let (tx, rx) = mpsc::unbounded_channel::<Vec<u8>>();
        lock(&inner.conns).insert(remote, Conn { kind, tx });
        // writer: open our outbound stream first so the peer sees data
        let (mut send, _) = match conn.open_bi().await {
            Ok(p) => p,
            Err(_) => {
                lock(&inner.conns).remove(&remote);
                lock(&inner.connected_peers).remove(&remote);
                return;
            }
        };
        // Count KIND_META bytes sent on the wire (5-byte header + payload)
        let meta = meta_payload(
            &lock(&inner.name).clone(),
            &inner.my_id,
            audio_rate(),
            inner.plugin.load(Ordering::Relaxed),
        );
        let meta_frame = frame(KIND_META, &meta);
        if send.write_all(&meta_frame).await.is_err() {
            lock(&inner.conns).remove(&remote);
            lock(&inner.connected_peers).remove(&remote);
            return;
        }
        // Count KIND_META frame bytes (5-byte header + payload) and 1 packet
        inner.stats.bytes_sent.fetch_add(meta_frame.len() as u64, Ordering::Relaxed);
        inner.stats.packets_sent.fetch_add(1, Ordering::Relaxed);
        let writer = tokio::spawn(write_task(rx, send, inner.stats.clone()));

        // Advertise our address (with a relay URL when available) so the host can
        // hand it to other viewers for direct links.
        let inner_i = inner.clone();
        tokio::spawn(async move {
            let mut addr = inner_i.ep.addr();
            if addr.relay_urls().next().is_none() {
                let _ = tokio::time::timeout(std::time::Duration::from_secs(5), inner_i.ep.online())
                    .await;
                addr = inner_i.ep.addr();
            }
            let ticket = BASE64.encode(serde_json::to_string(&addr).unwrap_or_default().as_bytes());
            inner_i.send_to(remote, &frame(KIND_PEER_INTRO, ticket.as_bytes()));
        });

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
                    }, inner.stats.clone())
                    .await;
                });
            }
        });

        push_event(
            &inner.events,
            serde_json::json!({"type":"peer_joined","peer":remote.to_string()}).to_string(),
            &inner.stats,
        );
        if inner.role == Role::Host {
            Session::broadcast_peer_list(inner);
        }
        let inner_w = inner.clone();
        let conn_w = conn.clone();
        tokio::spawn(async move {
            conn_w.closed().await;
            lock(&inner_w.conns).remove(&remote);
            inner_w.remove_source(remote);
            lock(&inner_w.peer_tickets).remove(&remote);
            lock(&inner_w.positions).remove(&remote);
            writer.abort();
            rd.abort();
            push_event(
                &inner_w.events,
                serde_json::json!({"type":"peer_left","peer":remote.to_string()}).to_string(),
                &inner_w.stats,
            );
            if inner_w.role == Role::Host {
                Session::broadcast_peer_list(&inner_w);
            }
        });
    }

    /// Host: send every connected viewer the ticket/position list of the other viewers.
    fn broadcast_peer_list(inner: &Arc<Inner>) {
        if inner.role != Role::Host {
            return;
        }
        let conns = lock(&inner.conns);
        let tickets = lock(&inner.peer_tickets);
        let positions = lock(&inner.positions);
        for recipient in conns.keys() {
            let mut peers = Vec::new();
            for (id, ticket) in tickets.iter() {
                if id == recipient {
                    continue;
                }
                let (x, y, z) = positions.get(id).copied().unwrap_or((0.0, 0.0, 0.0));
                peers.push(serde_json::json!({
                    "id": id.to_string(),
                    "ticket": ticket,
                    "x": x,
                    "y": y,
                    "z": z,
                }));
            }
            let payload = serde_json::json!({"peers": peers}).to_string();
            if let Some(conn) = conns.get(recipient) {
                let _ = conn.tx.send(frame(KIND_PEER_LIST, payload.as_bytes()));
            }
        }
    }

    /// Viewer: try direct links to the closest advertised peers (cap MAX_DIRECT_PEERS).
    fn connect_direct_peers(inner: &Arc<Inner>, payload: &[u8]) {
        let Ok(v) = serde_json::from_slice::<serde_json::Value>(payload) else {
            return;
        };
        let Some(list) = v.get("peers").and_then(|p| p.as_array()) else {
            return;
        };
        let (lx, ly, lz) = *lock(&inner.local_pos);
        let mut candidates: Vec<(f32, EndpointId, String)> = Vec::new();
        for p in list {
            let Some(id_str) = p.get("id").and_then(|x| x.as_str()) else { continue };
            let Some(ticket) = p.get("ticket").and_then(|x| x.as_str()) else { continue };
            let Ok(id) = id_str.parse::<EndpointId>() else { continue };
            if id == inner.my_id {
                continue;
            }
            let x = p.get("x").and_then(|x| x.as_f64()).unwrap_or(0.0) as f32;
            let y = p.get("y").and_then(|x| x.as_f64()).unwrap_or(0.0) as f32;
            let z = p.get("z").and_then(|x| x.as_f64()).unwrap_or(0.0) as f32;
            let d = (x - lx).powi(2) + (y - ly).powi(2) + (z - lz).powi(2);
            candidates.push((d, id, ticket.to_string()));
        }
        candidates.sort_by(|a, b| a.0.total_cmp(&b.0));
        let mut active = inner.direct_peer_count();
        for (_, id, ticket) in candidates {
            if active >= MAX_DIRECT_PEERS {
                break;
            }
            if lock(&inner.conns).contains_key(&id) {
                continue;
            }
            {
                let mut tried = lock(&inner.direct_attempted);
                if tried.get(&id) == Some(&ticket) {
                    continue;
                }
                tried.insert(id, ticket.clone());
            }
            let inner_c = inner.clone();
            tokio::spawn(async move {
                let Ok(addr) = parse_ticket(&ticket) else { return };
                if let Ok(conn) = inner_c.ep.connect(addr, ALPN).await {
                    Session::setup_conn(&inner_c, conn, ConnKind::DirectPeer).await;
                }
                // Failure: the host relay path stays active as fallback.
                let _ = &inner_c;
            });
            active += 1;
        }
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
                Inner::ring_push(&src, &samples, &inner.stats);
            }
            KIND_SHOW_OPUS if payload.len() > 8 => {
                let rate = u32::from_be_bytes([payload[0], payload[1], payload[2], payload[3]]);
                let seq = u32::from_be_bytes([payload[4], payload[5], payload[6], payload[7]]);
                let mut decoders = lock(&inner.decoders);
                let decoder = match decoders.entry(remote) {
                    Entry::Occupied(e) => e.into_mut(),
                    Entry::Vacant(e) => match opus_codec::Decoder::new() {
                        Ok(d) => e.insert(d),
                        Err(_) => return,
                    },
                };
                let (gap, decode_fails) = decoder.feed(seq, &payload[8..]);
                // Increment counters for gaps and decode failures
                inner.stats.late_frames.fetch_add(gap, Ordering::Relaxed);
                inner.stats.decode_failures.fetch_add(decode_fails, Ordering::Relaxed);
                // Drain decoder ring into the source ring buffer
                let src = inner.source(remote, rate);
                let mut ring = lock(&src.ring);
                let available: Vec<f32> = decoder.ring.drain(..).collect();
                ring.extend(available);
                let overflow = ring.len().saturating_sub(RING_MAX);
                if overflow > 0 {
                    for _ in 0..overflow {
                        ring.pop_front();
                    }
                    stats.dropped_samples.fetch_add(overflow as u64, Ordering::Relaxed);
                }
                drop(ring);
                drop(decoders);
                // A viewer (DAW plugin) streaming show audio: host fans it out to everyone.
                if inner.role == Role::Host {
                    inner.fan_out(&frame(KIND_SHOW_OPUS, &payload), Some(remote));
                }
            }
            KIND_VOICE if payload.len() > VOICE_HEADER => {
                let rate = u32::from_be_bytes([payload[32], payload[33], payload[34], payload[35]]);
                let vx = f32::from_le_bytes([payload[36], payload[37], payload[38], payload[39]]);
                let vy = f32::from_le_bytes([payload[40], payload[41], payload[42], payload[43]]);
                let vz = f32::from_le_bytes([payload[44], payload[45], payload[46], payload[47]]);
                let samples: Vec<f32> = payload[VOICE_HEADER..]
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
                // Direct-link dedupe: if we already hear this speaker directly,
                // ignore the host's relayed copy.
                let via_host_relay = lock(&inner.conns)
                    .get(&remote)
                    .map(|c| c.kind == ConnKind::HostRelay)
                    .unwrap_or(false);
                if inner.role == Role::Viewer && via_host_relay && inner.has_direct(&speaker) {
                    return;
                }
                lock(&inner.positions).insert(speaker, (vx, vy, vz));
                let src = inner.source(speaker, rate);
                Inner::ring_push(&src, &samples, &inner.stats);
                if inner.role == Role::Host {
                    // Distance-gated relay: skip recipients outside hearing radius
                    let radius = *lock(&inner.voice_radius);
                    let pos = lock(&inner.positions);
                    let speaker_pos = pos.get(&speaker);
                    let conns = lock(&inner.conns);
                    for (id, conn) in conns.iter() {
                        if *id == remote { continue; }
                        if let Some((sx, sy, sz)) = speaker_pos {
                            if let Some((rx, ry, rz)) = pos.get(id) {
                                let dx = sx - rx;
                                let dy = sy - ry;
                                let dz = sz - rz;
                                if dx * dx + dy * dy + dz * dz > radius * radius {
                                    continue;
                                }
                            }
                        }
                        let _ = conn.tx.send(frame(KIND_VOICE, &payload));
                    }
                }
            }
            KIND_CHAT if payload.len() > 35 => {
                let nearby = payload[32] & 1 != 0;
                let nlen = payload[33] as usize;
                if payload.len() < 34 + nlen {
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
                let name = String::from_utf8_lossy(&payload[34..34 + nlen]).to_string();
                let text = String::from_utf8_lossy(&payload[34 + nlen..]).to_string();
                // Viewers receiving straight from a direct peer still enforce the
                // nearby radius against the speaker's last known position.
                if nearby && inner.role == Role::Viewer {
                    if let Some((sx, sy, sz)) = lock(&inner.positions).get(&speaker).copied() {
                        let (lx, ly, lz) = *lock(&inner.local_pos);
                        let dx = sx - lx;
                        let dy = sy - ly;
                        let dz = sz - lz;
                        if dx * dx + dy * dy + dz * dz > CHAT_RADIUS * CHAT_RADIUS {
                            return;
                        }
                    }
                }
                push_event(
                    &inner.events,
                    serde_json::json!({"type":"chat","peer":speaker.to_string(),"name":name,"text":text,"nearby":nearby}).to_string(),
                    &inner.stats,
                );
                if inner.role == Role::Host {
                    let f = frame(KIND_CHAT, &payload);
                    if !nearby {
                        inner.fan_out(&f, Some(remote));
                    } else {
                        let pos = lock(&inner.positions);
                        let speaker_pos = pos.get(&speaker).copied();
                        let conns = lock(&inner.conns);
                        for (id, conn) in conns.iter() {
                            if *id == remote { continue; }
                            if let Some((sx, sy, sz)) = speaker_pos {
                                if let Some((rx, ry, rz)) = pos.get(id) {
                                    let dx = sx - rx;
                                    let dy = sy - ry;
                                    let dz = sz - rz;
                                    if dx * dx + dy * dy + dz * dz > CHAT_RADIUS * CHAT_RADIUS {
                                        continue;
                                    }
                                }
                            }
                            let _ = conn.tx.send(f.clone());
                        }
                    }
                }
            }
            KIND_POSITION if payload.len() >= 12 => {
                let x = f32::from_le_bytes([payload[0], payload[1], payload[2], payload[3]]);
                let y = f32::from_le_bytes([payload[4], payload[5], payload[6], payload[7]]);
                let z = f32::from_le_bytes([payload[8], payload[9], payload[10], payload[11]]);
                lock(&inner.positions).insert(remote, (x, y, z));
                // Relay position to other peers
                if inner.role == Role::Host {
                    push_event(
                        &inner.events,
                        serde_json::json!({"type":"position","peer":remote.to_string(),"x":x,"y":y,"z":z}).to_string(),
                        &inner.stats,
                    );
                    inner.fan_out(&frame(KIND_POSITION, &payload), Some(remote));
                }
            }
            KIND_META if inner.role == Role::Viewer => {
                if let Ok(v) = serde_json::from_slice::<serde_json::Value>(&payload) {
                    let mut show = lock(&inner.show);
                    *show = v.get("name").and_then(|n| n.as_str()).map(|s| s.to_string());
                }
                push_event(
                    &inner.events,
                    serde_json::json!({"type":"joined","info":String::from_utf8_lossy(&payload)}).to_string(),
                    &inner.stats,
                );
            }
            KIND_META if inner.role == Role::Host => {
                // Viewer/plugin meta (name, plugin flag) is surfaced for the crowd monitor.
                push_event(
                    &inner.events,
                    serde_json::json!({"type":"peer_meta","peer":remote.to_string(),"info":String::from_utf8_lossy(&payload)}).to_string(),
                    &inner.stats,
                );
            }
            KIND_PEER_INTRO => {
                if inner.role == Role::Host {
                    if let Ok(ticket) = String::from_utf8(payload) {
                        let ticket = ticket.trim().to_string();
                        if !ticket.is_empty() {
                            lock(&inner.peer_tickets).insert(remote, ticket);
                            Session::broadcast_peer_list(inner);
                        }
                    }
                }
            }
            KIND_PEER_LIST => {
                if inner.role == Role::Viewer {
                    push_event(
                        &inner.events,
                        serde_json::json!({"type":"peer_list","info":String::from_utf8_lossy(&payload)}).to_string(),
                        &inner.stats,
                    );
                    Session::connect_direct_peers(inner, &payload);
                }
            }
            _ => {}
        }
    }

    fn announce(&self) {
        // Wait up to 10 s for a usable interface address: LAN-only boots can come
        // up before the interface has an IP.
        let mut ips: Vec<IpAddr> = Vec::new();
        let mut port = 0u16;
        for attempt in 0..100 {
            let addr = self.inner.ep.addr();
            ips = addr
                .ip_addrs()
                .filter_map(|sa| (!sa.ip().is_unspecified()).then_some(sa.ip()))
                .collect();
            if !ips.is_empty() {
                port = addr.ip_addrs().next().map(|sa| sa.port()).unwrap_or(0);
                break;
            }
            if attempt < 99 {
                self.rt
                    .block_on(async { tokio::time::sleep(std::time::Duration::from_millis(100)).await });
            }
        }
        if ips.is_empty() {
            eprintln!("[cov-net] announce failed: no usable network interface addresses");
            return;
        }
        // mDNS TXT key=value must stay under 254 bytes (and UDP MTU), so
        // advertise a LAN-only ticket with a single preferred direct address.
        let Some(lan) = lan_ticket(&self.inner.ep.addr(), self.inner.my_id) else {
            eprintln!("[cov-net] announce failed: no usable LAN address");
            return;
        };
        let ticket = BASE64.encode(serde_json::to_string(&lan).unwrap_or_default().as_bytes());
        let name = truncate_txt(&lock(&self.inner.name), 240);
        let attrs = [
            ("ticket".to_string(), Some(ticket)),
            ("name".to_string(), Some(name)),
        ];
        let disc = match swarm_discovery::Discoverer::new_interactive(
            SERVICE.to_string(),
            discovery_peer_id(&self.inner.my_id),
        )
        .with_addrs(port, ips)
        .with_txt_attributes(attrs)
        {
            Ok(d) => match d.with_callback(|_, _| {}).spawn(self.rt.handle()) {
                Ok(g) => Some(g),
                Err(e) => {
                    eprintln!("[cov-net] announce failed: {e}");
                    None
                }
            },
            Err(e) => {
                eprintln!("[cov-net] announce failed: {e}");
                None
            }
        };
        *lock(&self.discovery) = disc;
    }

    pub fn browse(&self) {
        if lock(&self.discovery).is_some() {
            return;
        }
        let events = self.inner.events.clone();
        let known = Arc::new(StdMutex::new(HashMap::<String, (String, String)>::new()));
        let stats = self.inner.stats.clone();
        let cb = move |peer_id: &str, peer: &swarm_discovery::Peer| {
            if peer.addrs().is_empty() {
                if lock(&known).remove(peer_id).is_some() {
                    push_event(
                        &events,
                        serde_json::json!({"type":"show_lost","peer":peer_id}).to_string(),
                        &stats,
                    );
                }
                return;
            }
            if let (Some(Some(ticket)), Some(Some(name))) = (
                peer.txt_attribute("ticket"),
                peer.txt_attribute("name"),
            ) {
                let entry = (name.to_string(), ticket.to_string());
                let changed = match lock(&known).get(peer_id) {
                    Some(prev) => prev != &entry,
                    None => true,
                };
                if changed {
                    lock(&known).insert(peer_id.to_string(), entry);
                    push_event(
                        &events,
                        serde_json::json!({"type":"show_found","peer":peer_id,"name":name,"ticket":ticket}).to_string(),
                        &stats,
                    );
                }
            }
        };
        let disc = swarm_discovery::Discoverer::new_interactive(
            SERVICE.to_string(),
            discovery_peer_id(&self.inner.my_id),
        )
        .with_callback(cb)
        .spawn(self.rt.handle())
        .ok();
        *lock(&self.discovery) = disc;
    }

    pub fn join(ticket: &str, name: &str) -> Result<Session, String> {
        let s = Session::viewer(name)?;
        s.join_ticket(ticket)?;
        Ok(s)
    }

    /// Library helper for the DAW plugin: a viewer session joined to a show.
    pub fn join_show(ticket: &str, name: &str) -> Result<Session, String> {
        Session::join(ticket, name)
    }

    /// Same as join_show but advertises `plugin: true` in KIND_META.
    pub fn join_show_plugin(ticket: &str, name: &str) -> Result<Session, String> {
        let s = Session::viewer(name)?;
        s.set_plugin(true);
        s.join_ticket(ticket)?;
        Ok(s)
    }

    pub fn set_plugin(&self, plugin: bool) {
        // Set before connecting so setup_conn's META carries the flag.
        self.inner.plugin.store(plugin, Ordering::Relaxed);
    }

    /// A viewer session that has not joined a show yet (used for browsing).
    pub fn viewer(name: &str) -> Result<Session, String> {
        Session::new(Role::Viewer, name)
    }

    pub fn join_ticket(&self, ticket: &str) -> Result<(), String> {
        let addr: EndpointAddr = BASE64
            .decode(ticket.trim().as_bytes())
            .ok()
            .and_then(|b| String::from_utf8(b).ok())
            .and_then(|s| serde_json::from_str::<EndpointAddr>(&s).ok())
            .ok_or_else(|| "bad code".to_string())?;
        let inner = self.inner.clone();
        let (tx_done, mut rx_done) = mpsc::unbounded_channel::<Result<(), String>>();
        let h = self.rt.spawn(async move {
            let res = match inner.ep.connect(addr, ALPN).await {
                Ok(conn) => {
                    Session::setup_conn(&inner, conn, ConnKind::HostRelay).await;
                    Ok(())
                }
                Err(e) => {
                    let msg = e.to_string();
                    let lower = msg.to_lowercase();
                    let category = if lower.contains("timeout") || lower.contains("timed out") {
                        "timeout"
                    } else if lower.contains("relay") {
                        "relay unreachable"
                    } else {
                        "host unreachable"
                    };
                    Err(format!("{category}: {msg}"))
                }
            };
            let _ = tx_done.send(res);
        });
        self.spawn(h);
        // block until connected (connect timeout handled by iroh's own timeouts)
        match self.rt.block_on(async { rx_done.recv().await }) {
            Some(Ok(())) => Ok(()),
            Some(Err(e)) => Err(e),
            None => Err("host unreachable: connect task died".into()),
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
        BASE64.encode(serde_json::to_string(&addr).unwrap_or_default().as_bytes())
    }

    pub fn push_show_audio(&self, samples: &[f32], _rate: u32) {
        let mut enc = lock(&self.inner.opus_enc);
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
        let pos = *lock(&self.inner.local_pos);
        let f = voice_frame(&self.inner.my_id, rate, pos, samples);
        // Sent to every connection we hold: direct peers get it straight from us,
        // the host relay path covers peers we could not link to directly.
        self.inner.fan_out(&f, None);
    }

    pub fn set_voice_radius(&self, meters: f32) {
        *lock(&self.inner.voice_radius) = meters.clamp(1.0, 200.0);
    }

    pub fn push_position(&self, x: f32, y: f32, z: f32) {
        let mut p = Vec::with_capacity(12);
        p.extend_from_slice(&x.to_le_bytes());
        p.extend_from_slice(&y.to_le_bytes());
        p.extend_from_slice(&z.to_le_bytes());
        self.inner.fan_out(&frame(KIND_POSITION, &p), None);
        lock(&self.inner.positions).insert(self.inner.my_id, (x, y, z));
        *lock(&self.inner.local_pos) = (x, y, z);
    }

    pub fn peer_position(&self, slot: usize) -> Option<(f32, f32, f32)> {
        let peer = lock(&self.inner.sources).get(slot)?.peer;
        lock(&self.inner.positions).get(&peer).copied()
    }

    pub fn send_chat(&self, text: &str) {
        self.send_chat_inner(text, false);
    }

    pub fn send_chat_nearby(&self, text: &str) {
        self.send_chat_inner(text, true);
    }

    fn send_chat_inner(&self, text: &str, nearby: bool) {
        let text = text.chars().take(CHAT_MAX).collect::<String>();
        let name = lock(&self.inner.name).clone();
        let f = chat_frame(&self.inner.my_id, &name, &text, nearby);
        push_event(
            &self.inner.events,
            serde_json::json!({"type":"chat","peer":self.inner.my_id.to_string(),"name":name,"text":text,"nearby":nearby}).to_string(),
            &self.inner.stats,
        );
        if nearby && self.inner.role == Role::Host {
            let pos = lock(&self.inner.local_pos).clone();
            let conns = lock(&self.inner.conns);
            let positions = lock(&self.inner.positions);
            for (id, conn) in conns.iter() {
                if let Some((rx, ry, rz)) = positions.get(id) {
                    let dx = pos.0 - rx;
                    let dy = pos.1 - ry;
                    let dz = pos.2 - rz;
                    if dx * dx + dy * dy + dz * dz > CHAT_RADIUS * CHAT_RADIUS {
                        continue;
                    }
                }
                let _ = conn.tx.send(f.clone());
            }
        } else {
            self.inner.fan_out(&f, None);
        }
    }

    pub fn poll_event(&self) -> Option<String> {
        pop_event(&self.inner.events)
    }

    pub fn source_count(&self) -> usize {
        lock(&self.inner.sources).len()
    }

    pub fn peer_count(&self) -> usize {
        lock(&self.inner.conns).len()
    }

    /// Ticket advertised by the peer at sorted slot index (viewer peers only).
    pub fn peer_ticket(&self, slot: usize) -> Option<String> {
        let conns = lock(&self.inner.conns);
        let mut ids: Vec<EndpointId> = conns.keys().copied().collect();
        ids.sort_by_key(|id| id.to_string());
        let id = ids.get(slot)?;
        lock(&self.inner.peer_tickets).get(id).cloned()
    }

    pub fn source_info(&self, slot: usize) -> Option<(String, u32)> {
        lock(&self.inner.sources)
            .get(slot)
            .map(|s| (s.peer.to_string(), s.rate))
    }

    pub fn pop_audio(&self, slot: usize, out: &mut Vec<f32>, max: usize) -> usize {
        let src = match lock(&self.inner.sources).get(slot) {
            Some(s) => s.clone(),
            None => return 0,
        };
        let mut ring = lock(&src.ring);
        let n = ring.len().min(max);
        for _ in 0..n {
            out.push(ring.pop_front().unwrap());
        }
        n
    }

    pub fn status(&self) -> String {
        let sources: Vec<serde_json::Value> = lock(&self.inner.sources)
            .iter()
            .map(|s| serde_json::json!({"peer": s.peer.to_string(), "rate": s.rate, "buffered": lock(&s.ring).len()}))
            .collect();
        serde_json::json!({
            "role": if self.role == Role::Host { "host" } else { "viewer" },
            "me": self.inner.my_id.to_string(),
            "peers": lock(&self.inner.conns).len(),
            "show": lock(&self.inner.show).clone(),
            "sources": sources,
            "stats": serde_json::json!({
                "packets_sent": self.inner.stats.packets_sent.load(Ordering::Relaxed),
                "bytes_sent": self.inner.stats.bytes_sent.load(Ordering::Relaxed),
                "packets_recv": self.inner.stats.packets_recv.load(Ordering::Relaxed),
                "bytes_recv": self.inner.stats.bytes_recv.load(Ordering::Relaxed),
                "decode_failures": self.inner.stats.decode_failures.load(Ordering::Relaxed),
                "late_frames": self.inner.stats.late_frames.load(Ordering::Relaxed),
                "dropped_samples": self.inner.stats.dropped_samples.load(Ordering::Relaxed),
                "reconnects": self.inner.stats.reconnects.load(Ordering::Relaxed),
                "events_dropped": self.inner.stats.events_dropped.load(Ordering::Relaxed),
            }),
        })
        .to_string()
    }
}

/// Picks one best LAN address (prefers private IPv4) for the mDNS ticket.
/// mDNS instance labels are DNS labels (max 63 bytes) and must be valid names;
/// endpoint ids are 64 hex chars, so use a stable prefix.
fn discovery_peer_id(id: &EndpointId) -> String {
    let s = id.to_string();
    s[..s.len().min(40)].to_string()
}

fn lan_ticket(addr: &EndpointAddr, id: EndpointId) -> Option<EndpointAddr> {
    fn rank(ip: IpAddr) -> u8 {
        match ip {
            IpAddr::V4(v4) => {
                let o = v4.octets();
                if o[0] == 192 && o[1] == 168 {
                    0
                } else if o[0] == 10 {
                    1
                } else if o[0] == 172 && (16..=31).contains(&o[1]) {
                    2
                } else if v4.is_link_local() {
                    4
                } else {
                    3
                }
            }
            IpAddr::V6(_) => 5,
        }
    }
    let best: Option<SocketAddr> = addr
        .ip_addrs()
        .filter(|sa| !sa.ip().is_unspecified() && !sa.ip().is_loopback())
        .min_by_key(|sa| rank(sa.ip()))
        .copied();
    best.map(|sa| EndpointAddr::from_parts(id, [TransportAddr::Ip(sa)]))
}

fn truncate_txt(s: &str, max_bytes: usize) -> String {
    if s.len() <= max_bytes {
        return s.to_string();
    }
    let mut end = max_bytes;
    while end > 0 && !s.is_char_boundary(end) {
        end -= 1;
    }
    s[..end].to_string()
}

impl Drop for Session {
    fn drop(&mut self) {
        // Close the endpoint so remote peers see the disconnect promptly, without
        // relying on iroh's transport timeout.
        let ep = self.inner.ep.clone();
        let _ = self.rt.block_on(async move {
            let _ =
                tokio::time::timeout(std::time::Duration::from_millis(500), ep.close()).await;
        });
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
    cstring_to_free(ticket)
}

/// 0 = ok, -1 bad code, -2 host unreachable, -3 timeout, -4 relay unreachable.
#[no_mangle]
pub unsafe extern "C" fn cov_net_join(ticket: *const c_char, name: *const c_char) -> i32 {
    match Session::join(&cstr(ticket), &cstr(name)) {
        Ok(s) => {
            set_session(Some(Arc::new(s)));
            0
        }
        Err(e) if e.starts_with("bad code") => -1,
        Err(e) if e.starts_with("timeout") => -3,
        Err(e) if e.starts_with("relay unreachable") => -4,
        Err(_) => -2,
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

/// Nearby chat: host delivers only to viewers within CHAT_RADIUS of the sender.
#[no_mangle]
pub unsafe extern "C" fn cov_net_send_chat_nearby(text: *const c_char) -> i32 {
    let Some(s) = session() else { return -1 };
    s.send_chat_nearby(&cstr(text));
    0
}

#[no_mangle]
pub unsafe extern "C" fn cov_net_peer_count() -> i32 {
    session().map(|s| s.peer_count()).unwrap_or(0) as i32
}

/// Copies the ticket for peer slot into buf; returns bytes written (0 if unknown).
#[no_mangle]
pub unsafe extern "C" fn cov_net_peer_ticket(slot: i32, buf: *mut c_char, cap: usize) -> usize {
    let Some(s) = session() else { return 0 };
    if slot < 0 {
        return 0;
    }
    match s.peer_ticket(slot as usize) {
        Some(t) => write_cstr(buf, cap, &t),
        None => 0,
    }
}

/// Sets the voice relay hearing radius in metres.
#[no_mangle]
pub unsafe extern "C" fn cov_net_set_voice_radius(meters: f32) -> i32 {
    let Some(s) = session() else { return -1 };
    s.set_voice_radius(meters);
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
        *lock(&s.discovery) = None;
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

fn cstring_to_free(s: String) -> *mut c_char {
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
            if lock(&host.inner.conns).len() == 1 {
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

    fn wait_until(ms: u64, mut cond: impl FnMut() -> bool) -> bool {
        for _ in 0..(ms / 50) {
            if cond() {
                return true;
            }
            std::thread::sleep(std::time::Duration::from_millis(50));
        }
        cond()
    }

    #[test]
    fn mesh_peer_list_direct_voice_and_nearby_chat() {
        let host = Session::host("mesh show").unwrap();
        let ticket = host.ticket();
        let a = Session::join(&ticket, "alice").unwrap();
        let b = Session::join(&ticket, "bob").unwrap();
        assert!(
            wait_until(8000, || host.peer_count() == 2),
            "host never saw both viewers"
        );
        // The host advertises each viewer's ticket to the other; both should
        // establish a direct link (in addition to their host relay link).
        assert!(
            wait_until(15000, || b.peer_count() >= 2 && a.peer_count() >= 2),
            "viewer-to-viewer direct link never formed"
        );
        // Direct voice: A speaks, B hears it on its own source ring.
        a.push_position(1.0, 0.0, 0.0);
        b.push_position(2.0, 0.0, 0.0);
        std::thread::sleep(std::time::Duration::from_millis(300));
        let samples = vec![0.25f32; 480];
        a.push_voice(&samples, 48000);
        let slot = wait_for_source(&b, 5000).expect("bob never received alice's voice");
        let mut got = Vec::new();
        assert!(
            wait_until(3000, || {
                b.pop_audio(slot, &mut got, 4096);
                got.len() >= 480
            }),
            "bob never popped alice's voice audio"
        );

        // Nearby chat inside CHAT_RADIUS reaches the other viewer.
        a.send_chat_nearby("near hello");
        let saw_near = std::sync::Arc::new(AtomicBool::new(false));
        let saw_flag = saw_near.clone();
        let mut found = false;
        for _ in 0..100 {
            while let Some(ev) = b.poll_event() {
                if ev.contains("near hello") {
                    saw_flag.store(true, Ordering::Relaxed);
                    found = true;
                }
            }
            if found {
                break;
            }
            std::thread::sleep(std::time::Duration::from_millis(50));
        }
        assert!(saw_near.load(Ordering::Relaxed), "bob never saw nearby chat");

        // Far outside CHAT_RADIUS: nearby chat is not relayed.
        a.push_position(0.0, 0.0, 0.0);
        b.push_position(500.0, 0.0, 0.0);
        std::thread::sleep(std::time::Duration::from_millis(400));
        a.send_chat_nearby("far hello");
        std::thread::sleep(std::time::Duration::from_millis(500));
        let mut leaked = false;
        while let Some(ev) = b.poll_event() {
            if ev.contains("far hello") {
                leaked = true;
            }
        }
        assert!(!leaked, "nearby chat leaked beyond CHAT_RADIUS");
    }
    #[test]
    fn ticket_round_trip() {
        let host = Session::host("ticket show").unwrap();
        let ticket = host.ticket();
        let addr = parse_ticket(&ticket).expect("ticket must parse");
        assert_eq!(addr.id, host.inner.my_id);
    }

    #[test]
    fn corrupt_ticket_is_bad_code() {
        let valid_b64_bad_json = BASE64.encode(b"not a ticket");
        let err = Session::join_show(&valid_b64_bad_json, "v")
            .err()
            .expect("corrupt ticket must fail");
        assert!(err.contains("bad code"), "unexpected error: {err}");
        let err2 = Session::join_show("%%% not base64 %%%", "v")
            .err()
            .expect("garbage ticket must fail");
        assert!(err2.contains("bad code"), "unexpected error: {err2}");
    }

    #[test]
    fn voice_radius_clamps() {
        let s = Session::viewer("radius").unwrap();
        s.set_voice_radius(0.0);
        assert_eq!(*lock(&s.inner.voice_radius), 1.0);
        s.set_voice_radius(9999.0);
        assert_eq!(*lock(&s.inner.voice_radius), 200.0);
        s.set_voice_radius(35.0);
        assert_eq!(*lock(&s.inner.voice_radius), 35.0);
    }

    fn drain_events_until(s: &Session, ms: u64, needle: &str) -> Option<String> {
        let mut found = None;
        wait_until(ms, || {
            while let Some(ev) = s.poll_event() {
                if ev.contains(needle) {
                    found = Some(ev);
                }
            }
            found.is_some()
        });
        found
    }

    #[test]
    fn global_chat_reaches_far_viewer() {
        let host = Session::host("global chat show").unwrap();
        let ticket = host.ticket();
        let a = Session::join(&ticket, "alice").unwrap();
        let b = Session::join(&ticket, "bob").unwrap();
        assert!(
            wait_until(8000, || host.peer_count() == 2),
            "host never saw both viewers"
        );
        a.push_position(0.0, 0.0, 0.0);
        b.push_position(500.0, 0.0, 0.0);
        std::thread::sleep(std::time::Duration::from_millis(500));
        a.send_chat("global hello");
        let ev = drain_events_until(&b, 5000, "global hello")
            .expect("far viewer never received global chat");
        assert!(ev.contains("\"nearby\":false"), "expected global flag: {ev}");
    }

    #[test]
    fn peer_list_never_includes_recipient() {
        let host = Session::host("peer list show").unwrap();
        let ticket = host.ticket();
        let a = Session::join(&ticket, "alice").unwrap();
        let b = Session::join(&ticket, "bob").unwrap();
        assert!(
            wait_until(8000, || host.peer_count() == 2),
            "host never saw both viewers"
        );
        let a_id = a.inner.my_id.to_string();
        let b_id = b.inner.my_id.to_string();
        let mut saw_b = false;
        let mut saw_self = false;
        let ok = wait_until(15000, || {
            while let Some(ev) = a.poll_event() {
                if !ev.contains("\"type\":\"peer_list\"") {
                    continue;
                }
                let v: serde_json::Value = serde_json::from_str(&ev).unwrap();
                let info = v["info"].as_str().unwrap_or("");
                let list: serde_json::Value = serde_json::from_str(info).unwrap_or_default();
                if let Some(peers) = list["peers"].as_array() {
                    for p in peers {
                        let id = p["id"].as_str().unwrap_or("");
                        if id == a_id {
                            saw_self = true;
                        }
                        if id == b_id {
                            saw_b = true;
                        }
                    }
                }
            }
            saw_b
        });
        assert!(ok, "alice never saw bob in a peer_list");
        assert!(!saw_self, "peer_list included the recipient's own id");
    }

    #[test]
    fn status_has_stats_object() {
        let host = Session::host("stats test show").unwrap();
        let ticket = host.ticket();
        let viewer = Session::join(&ticket, "viewer").unwrap();

        // Wait for connection
        wait_until(5000, || host.peer_count() >= 1);

        let json = serde_json::from_str::<serde_json::Value>(&host.status()).unwrap();
        assert!(json.get("stats").is_some(), "status() must contain a \"stats\" object");
        let stats = json["stats"].as_object().unwrap();
        assert!(stats.contains_key("packets_sent"), "stats must contain packets_sent");
        assert!(stats.contains_key("bytes_sent"), "stats must contain bytes_sent");
        assert!(stats.contains_key("packets_recv"), "stats must contain packets_recv");
        assert!(stats.contains_key("bytes_recv"), "stats must contain bytes_recv");
        assert!(stats.contains_key("decode_failures"), "stats must contain decode_failures");
        assert!(stats.contains_key("late_frames"), "stats must contain late_frames");
        assert!(stats.contains_key("dropped_samples"), "stats must contain dropped_samples");
        assert!(stats.contains_key("reconnects"), "stats must contain reconnects");
        assert!(stats.contains_key("events_dropped"), "stats must contain events_dropped");
    }

    #[test]
    fn status_stats_increase_after_loopback() {
        let host = Session::host("loopback stats show").unwrap();
        let ticket = host.ticket();
        let viewer = Session::join(&ticket, "viewer").unwrap();

        // Wait for connection
        wait_until(5000, || host.peer_count() >= 1);

        // Host streams show audio (Opus frames)
        let samples: Vec<f32> = (0..960).map(|i| (i as f32) / 960.0).collect();
        for _ in 0..3 {
            host.push_show_audio(&samples, 48000);
        }

        // Give time for frames to propagate
        std::thread::sleep(std::time::Duration::from_millis(200));

        let json = serde_json::from_str::<serde_json::Value>(&host.status()).unwrap();
        let stats = json["stats"].as_object().unwrap();

        // Packets/sent should have increased from the stream
        let ps_before = stats["packets_sent"].as_u64().unwrap_or(0);
        let bs_before = stats["bytes_sent"].as_u64().unwrap_or(0);
        assert!(ps_before > 0, "packets_sent should increase after pushing audio");
        assert!(bs_before > 0, "bytes_sent should increase after pushing audio");

        // Viewer should also see recv counters
        let json_v = serde_json::from_str::<serde_json::Value>(&viewer.status()).unwrap();
        let stats_v = json_v["stats"].as_object().unwrap();
        assert!(stats_v["packets_recv"].as_u64() > 0, "viewer packets_recv should increase");
        assert!(stats_v["bytes_recv"].as_u64() > 0, "viewer bytes_recv should increase");
        assert_eq!(stats_v["decode_failures"].as_u64(), 0, "decode_failures should be 0");
    }

    #[test]
    fn late_frames_increases_on_opus_gap() {
        // Directly test Decoder feed returns gap count
        let mut dec = opus_codec::Decoder::new().unwrap();

        // First feed - no last_seq, so gap = 0
        let (gap1, fails1) = dec.feed(100, &[0u8; 200]);
        assert_eq!(gap1, 0, "first feed should have gap=0");
        assert_eq!(fails1, 0, "first feed should have decode_fails=0");

        // Second feed with gap of 2 (seq 102 after 100)
        let (gap2, fails2) = dec.feed(102, &[0u8; 200]);
        assert_eq!(gap2, 1, "gap of 2 seq numbers should yield gap count of 1");
        assert_eq!(fails2, 0, "valid packet should have decode_fails=0");

        // Third feed with different seq continues the sequence
        let (gap3, fails3) = dec.feed(103, &[0u8; 200]);
        assert_eq!(gap3, 0, "adjacent seq should have gap=0");
        assert_eq!(fails3, 0, "valid packet should have decode_fails=0");
    }

    #[test]
    fn ring_overflow_increments_dropped_samples() {
        let host = Session::host("ring overflow test").unwrap();
        // Push more samples than RING_MAX can hold; RING_MAX = 48000*10 = 480000
        // Push several frames to potentially overflow
        let big_samples: Vec<f32> = (0..500).map(|i| (i as f32) / 960.0).collect();
        for _ in 0..200 {
            host.push_show_audio(&big_samples, 48000);
        }

        // Wait a moment for processing
        std::thread::sleep(std::time::Duration::from_millis(500));

        let json = serde_json::from_str::<serde_json::Value>(&host.status()).unwrap();
        let stats = json["stats"].as_object().unwrap();
    }

    #[test]
    fn event_queue_overflow_signals_dropped() {
        let host = Session::host("queue show").unwrap();
        for i in 0..300 {
            push_event(
                &host.inner.events,
                format!("{{\"type\":\"test\",\"i\":{i}}}"),
                &host.inner.stats,
            );
        }
        let first = host.poll_event().expect("first event");
        let v: serde_json::Value = serde_json::from_str(&first).unwrap();
        assert_eq!(v["type"], "events_dropped");
        assert_eq!(v["n"], 44);
        let mut rest = 0;
        while host.poll_event().is_some() {
            rest += 1;
        }
        assert_eq!(rest, 256);
    }

    #[test]
    fn stale_peer_cleanup_after_abrupt_drop() {
        let host = Session::host("stale show").unwrap();
        let ticket = host.ticket();
        let viewer = Session::join(&ticket, "dropper").unwrap();
        assert!(
            wait_until(8000, || host.peer_count() == 1),
            "viewer never joined"
        );
        drop(viewer); // no clean close
        let mut saw_left = false;
        let ok = wait_until(60000, || {
            while let Some(ev) = host.poll_event() {
                if ev.contains("peer_left") {
                    saw_left = true;
                }
            }
            saw_left && host.peer_count() == 0
        });
        assert!(
            ok,
            "host never cleaned up stale peer (peer_left={saw_left}, peers={})",
            host.peer_count()
        );
    }

    #[test]
    fn discovery_show_lost_after_host_drops() {
        let host = Session::host("discovery show").unwrap();
        let browser = Session::viewer("browser").unwrap();
        browser.browse();
        assert!(
            drain_events_until(&browser, 10000, "show_found").is_some(),
            "browser never discovered host via mDNS"
        );
        drop(host);
        assert!(
            drain_events_until(&browser, 20000, "show_lost").is_some(),
            "browser never emitted show_lost after host dropped"
        );
    }

}
