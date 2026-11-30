sampler2D input : register(s0);

float uWidth          : register(c0);
float uHeight         : register(c1);
float uCornerRadius   : register(c2);
float uRefractStrength: register(c3);
float4 uTintColor     : register(c4);
float4 uRimColor      : register(c5);
float uIsLightMode    : register(c6);

float sdRoundedBox(float2 p, float2 b, float r)
{
    float2 q = abs(p) - b + r;
    return min(max(q.x, q.y), 0.0) + length(max(q, 0.0)) - r;
}

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float2 size = max(float2(uWidth, uHeight), float2(4.0, 4.0));
    float2 p = (uv - 0.5) * size;
    // Inset by 1.5px so AA edge reaches alpha=0 strictly inside UV bounds (prevents flat edge clipping)
    float2 halfSize = max(size * 0.5 - 1.5, float2(1.0, 1.0));
    float r = clamp(uCornerRadius - 1.5, 1.0, min(halfSize.x, halfSize.y));

    float dist = sdRoundedBox(p, halfSize, r);

    // Smooth anti-aliased edge mask
    float alphaMask = saturate(0.5 - dist);
    if (alphaMask <= 0.001)
    {
        return float4(0.0, 0.0, 0.0, 0.0);
    }

    // Analytical SDF outward normal for rounded rect
    float2 q = abs(p) - halfSize + r;
    float2 sgn = float2(p.x >= 0.0 ? 1.0 : -1.0, p.y >= 0.0 ? 1.0 : -1.0);
    float2 gradRaw = (q.x > 0.0 || q.y > 0.0)
        ? normalize(max(q, 0.0) + 1e-5)
        : (q.x > q.y ? float2(1.0, 0.0) : float2(0.0, 1.0));
    float2 normal = gradRaw * sgn;

    // Inner glass bevel thickness (~11 px)
    float bevelWidth = min(11.0, min(halfSize.x, halfSize.y) * 0.55);
    float innerDepth = saturate(-dist / max(bevelWidth, 1.0));
    float rimZone = pow(1.0 - innerDepth, 2.2);

    // Inward curved liquid refraction displacement + subtle RGB chromatic dispersion
    float2 refractPx = -normal * rimZone * uRefractStrength * 9.0;
    float2 refractUv = refractPx / size;
    float2 dispUv = (-normal * rimZone * uRefractStrength * 1.4) / size;

    float2 uvR = saturate(uv + refractUv + dispUv);
    float2 uvG = saturate(uv + refractUv);
    float2 uvB = saturate(uv + refractUv - dispUv);

    float3 bg;
    bg.r = tex2D(input, uvR).r;
    bg.g = tex2D(input, uvG).g;
    bg.b = tex2D(input, uvB).b;

    // Vibrancy / saturation boost (~1.24x)
    float luma = dot(bg, float3(0.299, 0.587, 0.114));
    bg = saturate(lerp(float3(luma, luma, luma), bg, 1.24));

    // Adaptive translucent glass tint
    float3 tinted = lerp(bg, uTintColor.rgb, uTintColor.a);

    // Subtle vertical glass sheen
    float verticalSheen = (0.5 - uv.y) * (uIsLightMode > 0.5 ? 0.045 : 0.032);
    tinted = saturate(tinted + verticalSheen);

    // Thin delicate Tahoe crystal rim concentrated on top-left & bottom-right bevel
    float2 lightDirTopLeft = normalize(float2(-0.62, -0.78));
    float2 lightDirBotRight = normalize(float2(0.62, 0.78));
    float specTopLeft = pow(saturate(dot(normal, lightDirTopLeft)), 1.8);
    float specBotRight = pow(saturate(dot(normal, lightDirBotRight)), 2.2) * 0.48;
    float edgeHighlight = pow(1.0 - saturate(-dist / 1.25), 1.9);
    float rimStrength = edgeHighlight * (0.14 + 0.86 * (specTopLeft + specBotRight));

    float3 finalRgb = saturate(tinted + uRimColor.rgb * (uRimColor.a * rimStrength));

    // Premultiplied alpha output for WPF
    return float4(finalRgb * alphaMask, alphaMask);
}
