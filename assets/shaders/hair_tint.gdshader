shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

uniform sampler2D hair_texture : source_color, filter_linear_mipmap, repeat_enable;
uniform vec3 hair_tint : source_color = vec3(0.25, 0.17, 0.11);

void fragment() {
    vec4 tex = texture(hair_texture, UV);
    if (tex.a < 0.5) discard;
    float shade = clamp(dot(tex.rgb, vec3(0.299, 0.587, 0.114)), 0.0, 1.0);
    ALBEDO = hair_tint * (0.45 + shade * 1.15);
    ROUGHNESS = 0.6;
    SPECULAR = 0.35;
}
