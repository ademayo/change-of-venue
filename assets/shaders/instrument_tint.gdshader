shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform bool use_tex = false;
uniform vec3 tint : source_color = vec3(1.0);
uniform float luma_base = 0.3;
uniform float luma_gain = 1.6;
uniform float roughness_v = 0.5;
uniform float metallic_v = 0.0;

void fragment() {
    float m = 1.0;
    if (use_tex) {
        vec3 t = texture(albedo_tex, UV).rgb;
        float l = dot(t, vec3(0.299, 0.587, 0.114));
        m = clamp(luma_base + luma_gain * l, 0.0, 1.8);
    }
    ALBEDO = tint * m;
    METALLIC = metallic_v;
    ROUGHNESS = roughness_v;
    SPECULAR = 0.5;
}
