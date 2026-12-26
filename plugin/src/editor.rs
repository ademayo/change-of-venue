//! Minimal egui editor using the House Lights palette.

use nih_plug::prelude::*;
use nih_plug_egui::{
    create_egui_editor,
    egui::{self, Color32, Vec2},
    resizable_window::ResizableWindow,
    EguiState,
};
use std::sync::atomic::Ordering;
use std::sync::Arc;

use crate::streamer::{StreamControl, STATUS_CONNECTING, STATUS_ERROR, STATUS_LIVE};
use crate::CovParams;

const BG: Color32 = Color32::from_rgb(0x0F, 0x21, 0x1C);
const PANEL: Color32 = Color32::from_rgb(0x17, 0x33, 0x2B);
const CREAM: Color32 = Color32::from_rgb(0xF2, 0xE9, 0xD8);
const TOMATO: Color32 = Color32::from_rgb(0xF4, 0x70, 0x49);
const CHALK: Color32 = Color32::from_rgb(0x8F, 0xC7, 0xE8);
const MUTED: Color32 = Color32::from_rgb(0x9F, 0xB5, 0xA9);

pub fn build(
    params: Arc<CovParams>,
    control: Arc<StreamControl>,
    editor_state: Arc<EguiState>,
) -> Option<Box<dyn Editor>> {
    create_egui_editor(
        editor_state.clone(),
        (),
        |_, _| {},
        move |egui_ctx, setter, _state| {
            egui_ctx.set_visuals(egui::Visuals {
                dark_mode: true,
                override_text_color: Some(CREAM),
                panel_fill: BG,
                window_fill: BG,
                extreme_bg_color: PANEL,
                ..Default::default()
            });

            ResizableWindow::new("cov-streamer")
                .min_size(Vec2::new(320.0, 200.0))
                .show(egui_ctx, editor_state.as_ref(), |ui| {
                    ui.label(egui::RichText::new("CHANGE OF VENUE — DAW STREAM").color(CHALK).size(12.0));
                    ui.add_space(6.0);

                    let mut code = params.show_code.lock().map(|s| s.clone()).unwrap_or_default();
                    ui.label(egui::RichText::new("SHOW CODE").color(MUTED).size(11.0));
                    if ui
                        .add(
                            egui::TextEdit::singleline(&mut code)
                                .hint_text("paste show code from the host")
                                .desired_width(f32::INFINITY),
                        )
                        .changed()
                    {
                        if let Ok(mut c) = params.show_code.lock() {
                            *c = code;
                        }
                    }

                    let mut name = params
                        .performer_name
                        .lock()
                        .map(|s| s.clone())
                        .unwrap_or_default();
                    ui.label(egui::RichText::new("PERFORMER NAME").color(MUTED).size(11.0));
                    if ui
                        .add(egui::TextEdit::singleline(&mut name).desired_width(f32::INFINITY))
                        .changed()
                    {
                        if let Ok(mut n) = params.performer_name.lock() {
                            *n = name;
                        }
                    }

                    ui.add_space(6.0);
                    let mut streaming = params.stream.value();
                    if ui
                        .add(egui::Button::new(
                            if streaming { "STOP STREAM" } else { "START STREAM" },
                        ))
                        .clicked()
                    {
                        streaming = !streaming;
                        setter.begin_set_parameter(&params.stream);
                        setter.set_parameter(&params.stream, streaming);
                        setter.end_set_parameter(&params.stream);
                    }
                    if ui.checkbox(&mut streaming, "Stream").changed() {
                        setter.begin_set_parameter(&params.stream);
                        setter.set_parameter(&params.stream, streaming);
                        setter.end_set_parameter(&params.stream);
                    }
                    ui.add_space(6.0);
                    let status = control.status.load(Ordering::Relaxed);
                    let (label, color) = match status {
                        STATUS_LIVE => ("LIVE", TOMATO),
                        STATUS_CONNECTING => ("CONNECTING", CHALK),
                        STATUS_ERROR => ("ERROR", TOMATO),
                        _ => ("OFF", MUTED),
                    };
                    ui.horizontal(|ui| {
                        ui.label(egui::RichText::new("STATUS").color(MUTED).size(11.0));
                        ui.label(egui::RichText::new(label).color(color).strong());
                    });
                    let latency = control.latency_ms.load(Ordering::Relaxed);
                    ui.label(egui::RichText::new(format!("LATENCY  {latency} ms")).color(CREAM).size(12.0));
                    let peak = f32::from_bits(control.peak.load(Ordering::Relaxed));
                    ui.label(egui::RichText::new(format!("PEAK  {:.2}", peak)).color(CREAM).size(12.0));
                    ui.add(
                        egui::ProgressBar::new(peak.clamp(0.0, 1.0))
                            .desired_width(f32::INFINITY)
                            .fill(TOMATO),
                    );
                    // Keep the DAW-visible read-only params in sync with the streamer.
                    if (params.latency.value() - latency as f32).abs() > 0.5 {
                        setter.begin_set_parameter(&params.latency);
                        setter.set_parameter(&params.latency, latency as f32);
                        setter.end_set_parameter(&params.latency);
                    }
                    if params.status.value() != status as i32 {
                        setter.begin_set_parameter(&params.status);
                        setter.set_parameter(&params.status, status as i32);
                        setter.end_set_parameter(&params.status);
                    }
                    ui.label(egui::RichText::new("Copy the show code from the host's stage HUD.").color(MUTED).size(10.0));
                });
        },
    )
}
