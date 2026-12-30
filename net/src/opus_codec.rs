//! Simple Opus codec for compressing show/voice audio over the wire.
//! Buffers raw PCM into 20ms frames (960 samples @ 48kHz), encodes to Opus,
//! and decodes on the receive side with basic silence-fill on packet loss.

use std::collections::VecDeque;

use opus1::{Application, Channels, OpusDecoder, OpusEncoder, SampleRate};

pub const FRAME_SIZE: usize = 960; // 20ms at 48kHz

/// Per-session encoder for show audio (host only).
pub struct Encoder {
    inner: OpusEncoder,
    buf: Vec<f32>,
    seq: u32,
}

impl Encoder {
    pub fn new() -> Result<Self, String> {
        let inner = OpusEncoder::new(SampleRate::Hz48000, Channels::Mono, Application::Audio)
            .map_err(|e| format!("opus encoder: {e}"))?;
        Ok(Self {
            inner,
            buf: Vec::with_capacity(FRAME_SIZE),
            seq: 0,
        })
    }

    /// Feed raw PCM samples. Returns zero or more (seq, opus_packet) pairs.
    pub fn push(&mut self, samples: &[f32]) -> Vec<(u32, Vec<u8>)> {
        self.buf.extend_from_slice(samples);
        let mut packets = Vec::new();
        while self.buf.len() >= FRAME_SIZE {
            let frame: Vec<f32> = self.buf.drain(..FRAME_SIZE).collect();
            let mut out = vec![0u8; 4000]; // Opus max packet
            match self.inner.encode(&frame, FRAME_SIZE, &mut out) {
                Ok(n) => {
                    out.truncate(n);
                    packets.push((self.seq, out));
                }
                Err(_) => {
                    // skip bad frame, still advance seq so the decoder detects loss
                }
            }
            self.seq += 1;
        }
        packets
    }

    /// Flush remaining buffered samples (pads with silence).
    // kept for session teardown flush; not wired yet
    #[allow(dead_code)]
    pub fn flush(&mut self) -> Vec<(u32, Vec<u8>)> {
        if self.buf.is_empty() {
            return vec![];
        }
        let pad = FRAME_SIZE - self.buf.len();
        self.buf.extend(std::iter::repeat(0.0f32).take(pad));
        self.push(&[])
    }

    // kept for sequence diagnostics; not wired yet
    #[allow(dead_code)]
    pub fn seq_num(&self) -> u32 {
        self.seq
    }
}

/// Per-source decoder (one per remote peer).
pub struct Decoder {
    inner: OpusDecoder,
    last_seq: Option<u32>,
    /// Ring of decoded PCM for the caller to pull.
    pub ring: VecDeque<f32>,
}

impl Decoder {
    pub fn new() -> Result<Self, String> {
        let inner = OpusDecoder::new(SampleRate::Hz48000, Channels::Mono)
            .map_err(|e| format!("opus decoder: {e}"))?;
        Ok(Self {
            inner,
            last_seq: None,
            ring: VecDeque::with_capacity(FRAME_SIZE * 4),
        })
    }

    /// Feed an Opus packet. If a gap in seq is detected, inserts silence.
    /// The decoded PCM is pushed into self.ring.
    /// Returns (gap_count, decode_failure_count) for this packet.
    pub fn feed(&mut self, seq: u32, data: &[u8]) -> (u64, u64) {
        let gap = match self.last_seq {
            Some(last) => {
                let d = seq.wrapping_sub(last);
                if d > 1 { d - 1 } else { 0 }
            }
            None => 0,
        };
        self.last_seq = Some(seq);

        let mut decode_fails: u64 = 0;

        // Fill gaps with silence (basic PLC)
        for _ in 0..gap {
            self.ring.extend(std::iter::repeat(0.0f32).take(FRAME_SIZE));
        }

        let mut out = vec![0f32; FRAME_SIZE];
        match self.inner.decode(data, FRAME_SIZE, &mut out) {
            Ok(_) => {}
            Err(_) => {
                decode_fails = 1;
                out.fill(0.0); // decode failure -> silence
            }
        }
        self.ring.extend(out);
        // Cap ring size
        while self.ring.len() > FRAME_SIZE * 64 {
            self.ring.drain(..FRAME_SIZE);
        }
        (gap as u64, decode_fails)
    }
}
