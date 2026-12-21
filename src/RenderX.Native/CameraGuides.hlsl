// P7.1 camera guides: per pixel of the double-wide stereo eye texture, the closest depth of the camera's MSAA depth
// buffer and the motion vector that depth implies for camera motion alone (no object motion).
// Output is in the orientation of the OpenXR swapchain image OpenComposite submits (its patch copies Unity's texture
// upside down; flip selects that), vectors in output pixels pointing to the previous position (DLSS convention).
// reproj[eye] maps this frame's clip position (D3D NDC, y up, device depth) to the previous frame's clip position.
#ifndef MSAA
#define MSAA 1
#endif

cbuffer Constants : register(b0)
{
    row_major float4x4 reproj[2];
    uint eyeWidth;
    uint height;
    uint samples;
    uint flip;
};

#if MSAA
Texture2DMS<float> depthIn : register(t0);
#else
Texture2D<float> depthIn : register(t0);
#endif
RWTexture2D<float> depthOut : register(u0);
RWTexture2D<float2> motionOut : register(u1);

[numthreads(8, 8, 1)]
void main(uint3 id : SV_DispatchThreadID)
{
    if (id.x >= eyeWidth * 2 || id.y >= height) return;
    uint eye = id.x >= eyeWidth ? 1 : 0;
    int2 source = int2(id.x, flip ? height - 1 - id.y : id.y);
#if MSAA
    float d = depthIn.Load(source, 0);
    for (uint s = 1; s < samples; ++s) d = max(d, depthIn.Load(source, s));   // reversed Z: max is closest
#else
    float d = depthIn.Load(int3(source, 0));
#endif
    float2 ndc = float2((id.x - eye * eyeWidth + 0.5) / eyeWidth * 2.0 - 1.0, 1.0 - (id.y + 0.5) / height * 2.0);
    float4 previous = mul(reproj[eye], float4(ndc, d, 1.0));
    float2 motion = 0;
    if (previous.w > 1e-6) motion = (previous.xy / previous.w - ndc) * float2(0.5 * eyeWidth, -0.5 * height);
    depthOut[id.xy] = d;
    motionOut[id.xy] = motion;
}
