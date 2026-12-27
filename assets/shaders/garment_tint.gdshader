shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

uniform sampler2D garment_texture : source_color, filter_linear_mipmap, repeat_enable;
uniform vec3 garment_tint : source_color = vec3(1.0);
uniform bool print_pattern = false;
uniform float luma_min = 0.0;
uniform float luma_max = 1.0;
// Slight inflation keeps the body mesh from poking through sleeves at sharp bends;
// tees need more so their hem clears jeans/shorts waistbands.
uniform float inflation = 0.008;

void vertex() {
    VERTEX += NORMAL * inflation;
}

void fragment() {
    vec4 tex = texture(garment_texture, UV);
    if (tex.a < 0.5) discard;
    float shade = clamp(dot(tex.rgb, vec3(0.299, 0.587, 0.114)), 0.0, 1.0);
    if (print_pattern) {
        // Stretch the print texture's own luma range so plaid and band prints stay readable.
        float p = clamp((shade - luma_min) / max(luma_max - luma_min, 0.001), 0.0, 1.0);
        ALBEDO = garment_tint * (0.16 + p * 1.25);
    } else {
        ALBEDO = garment_tint * (0.35 + shade * 0.9);
    }
    ROUGHNESS = 0.8;
    SPECULAR = 0.25;
}
