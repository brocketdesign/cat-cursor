"""Translate the pinned upstream pose, rig and pixel shader for a local Linux build."""
from pathlib import Path
import re
import sys

root = Path(__file__).resolve().parent.parent / "windows"
out = Path(sys.argv[1])


def lines(name, start, end):
    """Extract a range from the pinned C# source, inclusive."""
    return "\n".join((root / name).read_text().splitlines()[start - 1:end]) + "\n"


def convert(src):
    """Map the vector operations and common expression syntax to GLM and C++."""
    src = re.sub(r"\b(Act|EyeMode|Part|Animal|Accessory|Pose)\.", r"\1::", src)
    src = re.sub(r"(?<![\d.])(\d+)f\b", r"\1.0f", src)
    for before, after in [
        ("public ", ""), ("readonly ", ""), ("var ", "auto "), ("new V", "V"),
        ("ref Pose ", "Pose &"), ("ref ", ""), ("V3.Cross", "glm::cross"),
        ("V3.Mix", "glm::mix"), ("Style.Vec", "vec"), ("random(", "randomRange("),
        ("motion = default", "motion = {}"), ("Pose::Rest", "rest()"),
        ("Pose::Spring", "spring"), ("7f / n", "7.0f / n"),
    ]:
        src = src.replace(before, after)
    return src


def poses():
    """Keep the original joint parameters, gait, timing, and pose transitions."""
    def pose(first, last):
        """Create a zero-initialized pose with only specified joints set."""
        body = lines("Pose.cs", first, last).split("{", 1)[1].split("}")[0]
        body = re.sub(r"(\w+) = ", r"p.\1 = ", body)
        return "Pose p{}; " + re.sub(r",\s*(?=p\.)", "; ", body) + "; return p;"

    fields = lines("Pose.cs", 32, 33)
    data = "struct Pose {\n" + fields + "};\n"
    data += "Pose rest() {" + pose(35, 37) + "}\n"
    data += "V3 All(float x) { return V3(x); }\n"
    data += "Pose speed() {" + pose(40, 43) + "}\n"
    data += "Pose calm() {" + pose(44, 47) + "}\n"
    data += r"""
    /** @brief Integrate the upstream springs without aliasing the C++ struct. */
    void spring(Pose &p, Pose &v, Pose target, float rate, float dt) {
        using Values=std::array<float,42>;
        static const auto s=std::bit_cast<Values>(speed()), c=std::bit_cast<Values>(calm());
        auto x=std::bit_cast<Values>(p), u=std::bit_cast<Values>(v), g=std::bit_cast<Values>(target);
        int steps=std::max(1,int(std::ceil(dt*240)));
        float h=dt/steps;
        for(size_t i=0;i<x.size();++i) {
            float w=rate*s[i];
            for(int j=0;j<steps;++j) {
                u[i]=(u[i]+w*w*h*(g[i]-x[i]))/(1+2*c[i]*w*h);
                x[i]+=u[i]*h;
            }
        }
        p=std::bit_cast<Pose>(x);
        v=std::bit_cast<Pose>(u);
    }
    """
    data += "struct Animator {\n" + lines("Pose.cs", 69, 79)
    data += lines("Pose.cs", 85, 129) + "EyeMode eyes() {\n" + lines("Pose.cs", 135, 145)
    data += "float spin() {return " + lines("Pose.cs", 148, 148).split("=>")[1] + "}\n"
    data += "float viewSide() {return cos(heading)<=0?1:-1;}\n"
    data += lines("Pose.cs", 151, 283).replace("viewSide", "viewSide()") + ";"
    data = data.replace("if (act.Duration() is float d && t > d) t = d;", "")
    data = re.sub(r"^.*(?:if \(a == Act.play\)|if \(act == Act.play\) toyTime|toyShow \+=|case Act.play: rate|case Act.play: return|break; case Act.play: toy.Pose).*$", "", data, flags=re.M)
    data = data.replace("toyTime = x; toyShow = act == Act.play ? 1 : 0; ", "")
    data = data.replace(" || act == Act.play", "")
    data = data.replace("act == Act.run && (a == Act.idle || a == Act.walk)", "(act == Act.run && (a == Act.idle || a == Act.walk))")
    data = data.replace("switch (act)\n        {\n            case Act.leftPaw", "switch (act)\n        {\n            default: break;\n            case Act.leftPaw")
    data = data.replace("case Act.drag:\n", "case Act.drag: {\n").replace("break; case Act.roll:", "} break; case Act.roll:")
    for start, end in [("bothPaws", "meow"), ("meow", "purr"), ("purr", "default")]:
        data = data.replace(f"case Act.{start}:\n            "+{"bothPaws":"bool both","meow":"float k","purr":"p.head.y"}[start],
                            f"case Act.{start}: {{\n            "+{"bothPaws":"bool both","meow":"float k","purr":"p.head.y"}[start])
        target = "default:" if end == "default" else f"case Act.{end}:"
        data = data.replace("break; "+target, "} break; "+target, 1)
    return convert(data).replace("Pose motion;", "Pose motion{};")


def rig():
    """Convert the projected bones and their exact radii into GPU uniforms."""
    data = "struct Rig {\n" + lines("Rig.cs", 35, 35).replace("const float","static constexpr float")
    data += lines("Rig.cs", 36, 36).replace("const float","static constexpr float")
    data += "RigFrame o{};\n" + lines("Rig.cs", 40, 193) + ";"
    data = re.sub(r"^.*o\.bones\.Add.*$", "", data, flags=re.M)
    data = re.sub(r"^.*var tail = new List.*$", "", data, flags=re.M).replace("tail.Add(Flat(q));", "")
    data = re.sub(r"foreach \(float (\w+) in new\[\] \{ 1f, -1f \}\)", r"for (float \1 : {1.f,-1.f})", data)
    data = data.replace("V3? up = null", "V3 up = V3(0,0,1)").replace("up ?? new V3(0, 0, 1)", "up")
    data = data.replace("o.prims.Add(new Prim { a = ", "o.prims.push_back(Prim{")
    data = re.sub(r", (b|sh|up|info) = new V4", ", new V4", data)
    data = data.replace("o.prims.Count","o.prims.size()")
    data = data.replace("t1: 0.5f, side: side", "0, 0.5f, side").replace("t0: 0.5f, side: side","0.5f, 1, side")
    data = data.replace("side: side","0, 1, side").replace("t1: 0.5f","V3(0,0,1), 0, 0.5f").replace("t0: 0.5f","V3(0,0,1), 0.5f")
    data = data.replace("new Rig(","Rig(").replace("Style s,","const Style &s,")
    data = data.replace("float Rad(float t) =>", "auto Rad = [&](float t) { return").replace("float Line(float x) =>", "auto Line = [&](float x) { return")
    data = re.sub(r"(auto (?:Rad|Line) = .*?;)", r"\1 };", data)
    data = re.sub(r"(\w+\([^;\n{}]*?\)) => (.*?);",r"\1 {return \2;}",data)
    data = re.sub(r"(\([^;,\n]*?\))\.Unit",r"glm::normalize(\1)",data)
    data = data.replace("(new V3(-axis.z, 0, axis.x) + new V3(0, 0, 0.001f)).Unit","glm::normalize(new V3(-axis.z, 0, axis.x) + new V3(0, 0, 0.001f))")
    data = data.replace("(new V3(f.z, 0, -f.x) + new V3(0.001f, 0, 0)).Unit","glm::normalize(new V3(f.z, 0, -f.x) + new V3(0.001f, 0, 0))")
    # GLM requires scalar vector factors to have matching precision.
    data = re.sub(r"\* ([234])(?=[,;])",r"* \1.0f",data)
    return convert(data)


def shader():
    """Map the Direct3D shader to OpenGL with two std140 uniform blocks."""
    body = lines("cat.hlsl", 1, 3) + """
layout(std140,binding=0) uniform C0 { U u; };
layout(std140,binding=1) uniform C1 { Prim pr[100]; };
layout(location=0) out vec4 result;
""" + lines("cat.hlsl",8,180)
    body = re.sub(r"\(\(float3\)\((.*?)\)\)",r"vec3(\1)",body)
    for a,b in [("float2","vec2"),("float3","vec3"),("float4","vec4"),("lerp","mix"),
                ("frac(","fract("),("atan2(","atan("),("[unroll]",""),("[loop]",""),
                ("vec4 pos : SV_Position) : SV_Target","vec4 pos)"),(" + 7 :"," + 7.0 :")]:
        body=body.replace(a,b)
    body=body.replace("if (pat == 1) {", """if (pat == 6 || pat == 7) {
        if (part <= 6 && part != 2) m=1;
        if (pat==7 && (part==8 || (part==2 && uu > -.25))) m=1;
    } else if (pat == 1) {""")
    return "#version 430 core\n"+body+"\nvoid main(){ result=fs(gl_FragCoord); }\n"


(out/"rig.inc").write_text(poses()+"\n"+rig())
(out/"cat.frag").write_text(shader())
(out/"shader.inc").write_text('R"GLSL('+shader()+')GLSL"')
