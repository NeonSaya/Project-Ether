#ifndef ETHER_WINGS_INCLUDED
#define ETHER_WINGS_INCLUDED

TEXTURE2D(_WingPalette);
SAMPLER(sampler_WingPalette);
float4 _WingCue;
float4 _WingTimbre;

// 同一条灯有连续的暗芯、行进中的亮峰和外沿散射。纵坐标属于真实灯条，不随相机移动。
void EtherWings_float(float4 Rail, out float3 Radiance)
{
    Radiance = 0.0;
#if !defined(SHADERGRAPH_PREVIEW)
    float3 tint = SAMPLE_TEXTURE2D(_WingPalette, sampler_WingPalette, float2(Rail.x, _WingTimbre.w)).rgb;
    float side = step(.5,Rail.x);
    float bank = frac(2.0 * Rail.x);
    float zone = frac((bank*64.0-8.0)/12.0);
    float pan = _WingCue.w - .5;
    float t = Rail.z;
    float spread = abs(Rail.w);
    float beam = saturate(1.0 - spread * .75);
    float glow = saturate(1.0 - spread / 5.3);
    float taper = smoothstep(.0,.105,t) * (1.0 - smoothstep(.83,1.0,t));
    float edge = taper * Rail.y * (beam*beam + .13*glow*glow);
    float theme = _WingCue.y;
    float reply = smoothstep(.1,.82,_WingCue.z);
    float wave = (zone-.5)*(.18+.22*_WingTimbre.y) + (side-.5)*.073;
    float focus = lerp(.32,.19,theme) + .48*reply + pan*(.24+.12*_WingTimbre.x) + wave;
    float dist = abs(focus-t);
    float crest = 1.0 - smoothstep(.01,.26+.10*_WingTimbre.z,dist);
    float tip = 1.0 - smoothstep(.0,.049,dist);
    // 保留间隔暗位，波峰经过才泛出银白。重现段把高光交给远端的一组。
    float open = .5 + .5*cos(6.2831853*(zone*.94 - pan*.72 + side*.043 + reply*.46));
    float gate = .34 + .66 * open;
    float peak = gate * (crest * (1.32 + theme*.8 + reply*.8) + tip*1.1);
    float base = .24 + gate*.50 + .20*(1.0 - theme);
    float3 silver = lerp(tint,max(tint.r,max(tint.g,tint.b)).xxx,.38*tip+.15*reply);
    Radiance = _WingCue.x * edge * (base*tint + peak*silver);
#endif
}
#endif
