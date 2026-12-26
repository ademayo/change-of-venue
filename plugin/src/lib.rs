//! Change of Venue DAW plugin: stream a track's mix into a running show.
//!
//! VST3 + CLAP via nih-plug. process() is realtime-safe: it only downmixes
//! samples into an rtrb ring; a worker thread resamples to 48 kHz, connects to
//! the show host and pushes Opus-framed show audio through cov-net.

// upstream nih_plug/vst3_com macro expands with a trailing semicolon
#![allow(semicolon_in_expressions_from_non_local_macros)]

mod editor;
mod streamer;

use nih_plug::prelude::*;
use nih_plug_egui::EguiState;
use std::sync::atomic::Ordering;
use std::sync::{Arc, Mutex};

use streamer::Streamer;

pub struct CovPlugin {
    params: Arc<CovParams>,
    streamer: Streamer,
}

#[derive(Params)]
pub struct CovParams {
    #[persist = "editor-state"]
    pub editor_state: Arc<EguiState>,

    /// Show code (iroh ticket). nih-plug has no string parameters, so this is a
    /// persisted field edited in the plugin window.
    #[persist = "show-code"]
    pub show_code: Mutex<String>,

    #[persist = "performer-name"]
    pub performer_name: Mutex<String>,

    #[id = "stream"]
    pub stream: BoolParam,

    /// Read-only: current streaming latency in ms (updated by the editor).
    #[id = "latency"]
    pub latency: FloatParam,

    /// Read-only: 0 Off, 1 Connecting, 2 Live, 3 Error (updated by the editor).
    #[id = "status"]
    pub status: IntParam,
}

impl Default for CovPlugin {
    fn default() -> Self {
        Self {
            params: Arc::new(CovParams::default()),
            streamer: Streamer::new(),
        }
    }
}

impl Default for CovParams {
    fn default() -> Self {
        Self {
            editor_state: EguiState::from_size(360, 280),
            show_code: Mutex::new(String::new()),
            performer_name: Mutex::new("DAW Stream".to_string()),
            stream: BoolParam::new("Stream", false),
            latency: FloatParam::new("Latency", 0.0, FloatRange::Linear { min: 0.0, max: 2000.0 })
                .with_unit(" ms")
                .non_automatable(),
            status: IntParam::new("Status", 0, IntRange::Linear { min: 0, max: 3 })
                .non_automatable(),
        }
    }
}

impl Plugin for CovPlugin {
    const NAME: &'static str = "Change of Venue Streamer";
    const VENDOR: &'static str = "Change of Venue";
    const URL: &'static str = "https://github.com/";
    const EMAIL: &'static str = "noreply@example.com";
    const VERSION: &'static str = env!("CARGO_PKG_VERSION");

    const AUDIO_IO_LAYOUTS: &'static [AudioIOLayout] = &[
        AudioIOLayout {
            main_input_channels: NonZeroU32::new(2),
            main_output_channels: NonZeroU32::new(2),
            ..AudioIOLayout::const_default()
        },
        AudioIOLayout {
            main_input_channels: NonZeroU32::new(1),
            main_output_channels: NonZeroU32::new(1),
            ..AudioIOLayout::const_default()
        },
    ];

    const SAMPLE_ACCURATE_AUTOMATION: bool = true;
    type SysExMessage = ();
    type BackgroundTask = ();

    fn params(&self) -> Arc<dyn Params> {
        self.params.clone()
    }

    fn editor(&mut self, _async_executor: AsyncExecutor<Self>) -> Option<Box<dyn Editor>> {
        editor::build(
            self.params.clone(),
            self.streamer.control(),
            self.params.editor_state.clone(),
        )
    }

    fn initialize(
        &mut self,
        _audio_io_layout: &AudioIOLayout,
        buffer_config: &BufferConfig,
        _context: &mut impl InitContext<Self>,
    ) -> bool {
        // Re-initialized by the host on sample-rate changes; the worker picks
        // the new rate up and resets its resampler.
        self.streamer.set_source_rate(buffer_config.sample_rate.round() as u32);
        true
    }

    fn process(
        &mut self,
        buffer: &mut Buffer,
        _aux: &mut AuxiliaryBuffers,
        _context: &mut impl ProcessContext<Self>,
    ) -> ProcessStatus {
        // Stream request lives in a plain atomic so process() never locks.
        self.streamer
            .control()
            .requested
            .store(self.params.stream.value(), Ordering::Relaxed);
        let channels = buffer.as_slice();
        let ch_count = channels.len();
        if ch_count == 0 {
            return ProcessStatus::KeepAlive;
        }
        let frames = channels[0].len();
        for i in 0..frames {
            let mut sum = 0.0f32;
            for ch in channels.iter() {
                sum += ch[i];
            }
            // Equal-power-ish downmix (average) to mono; pass-through audio untouched.
            self.streamer.push_sample(sum / ch_count as f32);
        }
        ProcessStatus::KeepAlive
    }
}

impl ClapPlugin for CovPlugin {
    const CLAP_ID: &'static str = "com.changeofvenue.streamer";
    const CLAP_DESCRIPTION: Option<&'static str> =
        Some("Stream a DAW mix into a Change of Venue show");
    const CLAP_MANUAL_URL: Option<&'static str> = Some(Self::URL);
    const CLAP_SUPPORT_URL: Option<&'static str> = None;
    const CLAP_FEATURES: &'static [ClapFeature] = &[
        ClapFeature::AudioEffect,
        ClapFeature::Stereo,
        ClapFeature::Mono,
        ClapFeature::Utility,
    ];
}

impl Vst3Plugin for CovPlugin {
    const VST3_CLASS_ID: [u8; 16] = *b"CovDawStreamer16";
    const VST3_SUBCATEGORIES: &'static [Vst3SubCategory] =
        &[Vst3SubCategory::Fx, Vst3SubCategory::Tools];
}

nih_export_clap!(CovPlugin);
nih_export_vst3!(CovPlugin);
