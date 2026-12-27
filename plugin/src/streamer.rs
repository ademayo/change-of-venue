//! Realtime-safe bridge from the DAW process() callback to the cov-net worker thread.
//! process() only pushes mono samples into an rtrb ring; the worker thread drains,
//! resamples to 48 kHz, connects the session and pushes show audio.

use std::sync::atomic::{AtomicBool, AtomicU32, AtomicU8, Ordering};
use std::sync::{Arc, Mutex};
use std::thread::{self, JoinHandle};
use std::time::Duration;

pub const STATUS_OFF: u8 = 0;
pub const STATUS_CONNECTING: u8 = 1;
pub const STATUS_LIVE: u8 = 2;
pub const STATUS_ERROR: u8 = 3;

pub struct StreamControl {
    pub requested: AtomicBool,
    pub status: AtomicU8,
    pub peak: AtomicU32, // f32 bits
    pub latency_ms: AtomicU32,
    pub source_rate: AtomicU32,
    pub show_code: Mutex<String>,
    pub performer_name: Mutex<String>,
}

pub struct Streamer {
    producer: rtrb::Producer<f32>,
    control: Arc<StreamControl>,
    _worker: JoinHandle<()>,
}

impl Streamer {
    pub fn new() -> Self {
        let (producer, consumer) = rtrb::RingBuffer::new(48000 * 4);
        let control = Arc::new(StreamControl {
            requested: AtomicBool::new(false),
            status: AtomicU8::new(STATUS_OFF),
            peak: AtomicU32::new(0),
            latency_ms: AtomicU32::new(0),
            source_rate: AtomicU32::new(48000),
            show_code: Mutex::new(String::new()),
            performer_name: Mutex::new("DAW Stream".to_string()),
        });
        let ctl = control.clone();
        let _worker = thread::spawn(move || run_worker(consumer, ctl));
        Self {
            producer,
            control,
            _worker,
        }
    }

    pub fn control(&self) -> Arc<StreamControl> {
        self.control.clone()
    }

    /// Realtime-safe: called from process() once per frame with the downmixed mono sample.
    #[inline]
    pub fn push_sample(&mut self, sample: f32) {
        if self.control.requested.load(Ordering::Relaxed) {
            // Drop when the ring is full rather than blocking the DAW.
            let _ = self.producer.push(sample);
        }
    }

    pub fn set_source_rate(&self, rate: u32) {
        if rate >= 8000 {
            self.control.source_rate.store(rate, Ordering::Relaxed);
        }
    }
}

impl Default for Streamer {
    fn default() -> Self {
        Self::new()
    }
}

fn drain(consumer: &mut rtrb::Consumer<f32>, out: &mut Vec<f32>) {
    while consumer.slots() > 0 {
        match consumer.pop() {
            Ok(s) => out.push(s),
            Err(_) => break,
        }
    }
}

/// Linear resampler from `source_rate` to 48 kHz. Allocation happens on the worker
/// thread only, never in process().
// shortcut: linear resampling instead of rubato; swap in rubato if aliasing matters for full-band music.
struct Resampler {
    source_rate: u32,
    buf: Vec<f32>,
    pos: f64,
}

impl Resampler {
    fn new(source_rate: u32) -> Self {
        Self {
            source_rate,
            buf: Vec::new(),
            pos: 0.0,
        }
    }

    fn process(&mut self, input: &[f32], out: &mut Vec<f32>) {
        out.clear();
        if self.source_rate == 48000 {
            out.extend_from_slice(input);
            return;
        }
        self.buf.extend_from_slice(input);
        let step = self.source_rate as f64 / 48000.0;
        while self.pos + 1.0 < self.buf.len() as f64 {
            let i = self.pos as usize;
            let f = (self.pos - i as f64) as f32;
            out.push(self.buf[i] + (self.buf[i + 1] - self.buf[i]) * f);
            self.pos += step;
        }
        let drop = (self.pos.floor() as usize).min(self.buf.len().saturating_sub(1));
        if drop > 0 {
            self.buf.drain(..drop);
            self.pos -= drop as f64;
        }
    }
}

fn run_worker(mut consumer: rtrb::Consumer<f32>, ctl: Arc<StreamControl>) {
    let mut session: Option<cov_net::Session> = None;
    let mut raw: Vec<f32> = Vec::with_capacity(4096);
    let mut out: Vec<f32> = Vec::with_capacity(4096);
    let mut resampler = Resampler::new(48000);

    loop {
        let requested = ctl.requested.load(Ordering::Relaxed);
        if !requested {
            if session.take().is_some() {
                ctl.status.store(STATUS_OFF, Ordering::Relaxed);
                ctl.latency_ms.store(0, Ordering::Relaxed);
            }
            raw.clear();
            drain(&mut consumer, &mut raw);
            resampler.buf.clear();
            resampler.pos = 0.0;
            thread::sleep(Duration::from_millis(10));
            continue;
        }

        // Host dropped: detach the dead session so the loop reconnects.
        if session.as_ref().is_some_and(|s| s.peer_count() == 0) {
            session = None;
            ctl.status.store(STATUS_ERROR, Ordering::Relaxed);
            ctl.latency_ms.store(0, Ordering::Relaxed);
            // brief backoff so the ERROR status is visible before retrying
            thread::sleep(Duration::from_millis(300));
            continue;
        }

        if session.is_none() {
            let code = ctl.show_code.lock().map(|s| s.trim().to_string()).unwrap_or_default();
            let name = ctl
                .performer_name
                .lock()
                .map(|s| s.clone())
                .unwrap_or_else(|_| "DAW Stream".to_string());
            if code.is_empty() {
                ctl.status.store(STATUS_ERROR, Ordering::Relaxed);
                thread::sleep(Duration::from_millis(100));
                continue;
            }
            ctl.status.store(STATUS_CONNECTING, Ordering::Relaxed);
            match cov_net::Session::join_show_plugin(&code, &name) {
                Ok(s) => {
                    session = Some(s);
                    ctl.status.store(STATUS_LIVE, Ordering::Relaxed);
                }
                Err(_) => {
                    ctl.status.store(STATUS_ERROR, Ordering::Relaxed);
                    thread::sleep(Duration::from_millis(300));
                    continue;
                }
            }
        }

        let rate = ctl.source_rate.load(Ordering::Relaxed).max(8000);
        if rate != resampler.source_rate {
            // DAW sample-rate change: start a fresh resampler.
            resampler = Resampler::new(rate);
        }

        raw.clear();
        drain(&mut consumer, &mut raw);
        if raw.is_empty() {
            thread::sleep(Duration::from_millis(2));
            continue;
        }

        let mut peak = 0f32;
        for &s in &raw {
            peak = peak.max(s.abs());
        }
        let old_peak = f32::from_bits(ctl.peak.load(Ordering::Relaxed));
        ctl.peak
            .store((old_peak * 0.85).max(peak).to_bits(), Ordering::Relaxed);

        resampler.process(&raw, &mut out);
        if let Some(s) = &session {
            if !out.is_empty() {
                s.push_show_audio(&out, 48000);
            }
            // Ring fill + Opus framing as a rough latency estimate.
            let buffered = resampler.buf.len() + raw.len() + (out.len() % 960);
            let latency = (buffered as u32) * 1000 / 48000 + 20;
            ctl.latency_ms.store(latency, Ordering::Relaxed);
        }
        thread::sleep(Duration::from_millis(2));
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn streamer_pushes_audio_to_viewer() {
        let host = cov_net::Session::host("plugin show").unwrap();
        let ticket = host.ticket();
        let viewer = cov_net::Session::join(&ticket, "listener").unwrap();
        for _ in 0..100 {
            if host.peer_count() >= 1 {
                break;
            }
            thread::sleep(Duration::from_millis(50));
        }
        assert!(host.peer_count() >= 1, "viewer never joined host");

        let mut streamer = Streamer::new();
        let ctl = streamer.control();
        *ctl.show_code.lock().unwrap() = ticket;
        *ctl.performer_name.lock().unwrap() = "DAW Stream".to_string();
        ctl.source_rate.store(44100, Ordering::Relaxed);
        ctl.requested.store(true, Ordering::Relaxed);

        // Push enough 44.1 kHz samples for at least a few 48 kHz Opus frames.
        for i in 0..(44100 / 2) {
            let s = (i as f32 * 440.0 * std::f32::consts::TAU / 44100.0).sin() * 0.5;
            streamer.push_sample(s);
            if i % 512 == 0 {
                thread::sleep(Duration::from_millis(1));
            }
        }

        // Wait for the connection and received audio on the viewer.
        let mut got = 0usize;
        for _ in 0..200 {
            if viewer.source_count() > 0 {
                let mut buf = Vec::new();
                got += viewer.pop_audio(0, &mut buf, 8192);
                if got > 0 {
                    break;
                }
            }
            thread::sleep(Duration::from_millis(50));
        }
        ctl.requested.store(false, Ordering::Relaxed);
        assert!(ctl.status.load(Ordering::Relaxed) != STATUS_CONNECTING);
        assert!(got > 0, "viewer never received streamed plugin audio");
    }

    #[test]
    fn resampler_converts_rates() {
        let mut r = Resampler::new(96000);
        let input: Vec<f32> = (0..9600).map(|i| i as f32).collect();
        let mut out = Vec::new();
        r.process(&input, &mut out);
        assert!((out.len() as i32 - 4800).abs() < 4, "got {} samples", out.len());
        let mut r2 = Resampler::new(44100);
        let mut out2 = Vec::new();
        r2.process(&input, &mut out2);
        assert!(out2.len() > 10000);
    }
    fn wait_status(ctl: &StreamControl, want: u8, ms: u64) -> bool {
        for _ in 0..(ms / 25) {
            if ctl.status.load(Ordering::Relaxed) == want {
                return true;
            }
            thread::sleep(Duration::from_millis(25));
        }
        ctl.status.load(Ordering::Relaxed) == want
    }

    #[test]
    fn worker_reconnects_after_host_restart() {
        let host1 = cov_net::Session::host("show one").unwrap();
        let streamer = Streamer::new();
        let ctl = streamer.control();
        *ctl.show_code.lock().unwrap() = host1.ticket();
        ctl.requested.store(true, Ordering::Relaxed);
        assert!(wait_status(&ctl, STATUS_LIVE, 30000), "never connected to host 1");

        drop(host1);
        assert!(
            wait_status(&ctl, STATUS_ERROR, 30000),
            "status never went ERROR after host dropped (now {})",
            ctl.status.load(Ordering::Relaxed)
        );

        let host2 = cov_net::Session::host("show two").unwrap();
        *ctl.show_code.lock().unwrap() = host2.ticket();
        // Slow/loaded CI (notably Windows) can take a while to finish the stale
        // join attempt and dial the restarted host.
        assert!(wait_status(&ctl, STATUS_LIVE, 30000), "never reconnected to host 2");
        for _ in 0..100 {
            if host2.peer_count() >= 1 {
                break;
            }
            thread::sleep(Duration::from_millis(25));
        }
        ctl.requested.store(false, Ordering::Relaxed);
        assert!(host2.peer_count() >= 1, "new host never saw the plugin peer");
    }

    #[test]
    fn push_sample_drops_when_ring_full_without_blocking() {
        let mut streamer = Streamer::new();
        let ctl = streamer.control();
        ctl.requested.store(true, Ordering::Relaxed);
        let start = std::time::Instant::now();
        for i in 0..200_000 {
            streamer.push_sample((i as f32) * 0.001);
        }
        let elapsed = start.elapsed();
        ctl.requested.store(false, Ordering::Relaxed);
        assert!(elapsed < Duration::from_secs(1), "push_sample blocked: {elapsed:?}");
    }

}
