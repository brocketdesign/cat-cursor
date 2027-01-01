// Simple 2D premultiplied-alpha vertex-colored geometry shader for toys, yarn ball,
// hero power effects, particles, hearts, and subtle overlays.

struct ScreenUniform {
    size: vec2<f32>,
    _pad: vec2<f32>,
};

@group(0) @binding(0) var<uniform> screen: ScreenUniform;

struct VsIn {
    @location(0) pos: vec2<f32>,   // screen pixels (origin top-left)
    @location(1) color: vec4<f32>, // straight RGBA
};

struct VsOut {
    @builtin(position) pos: vec4<f32>,
    @location(0) color: vec4<f32>,
};

@vertex
fn vs(in: VsIn) -> VsOut {
    let ndc = vec2<f32>(
        (in.pos.x / screen.size.x) * 2.0 - 1.0,
        1.0 - (in.pos.y / screen.size.y) * 2.0,
    );
    var out: VsOut;
    out.pos = vec4<f32>(ndc, 0.0, 1.0);
    // Output premultiplied alpha
    out.color = vec4<f32>(in.color.rgb * in.color.a, in.color.a);
    return out;
}

@fragment
fn fs(in: VsOut) -> @location(0) vec4<f32> {
    return in.color;
}
