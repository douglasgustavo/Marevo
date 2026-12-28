// Vidro líquido: refrata o fundo perto da borda, satura as cores e acende o contorno.
sampler2D input : register(s0);
float2 size : register(c0);      // tamanho do elemento
float radius : register(c1);
float depth : register(c2);      // largura da borda curva
float strength : register(c3);   // desvio máximo, no contorno
float saturation : register(c4);
float shine : register(c5);

float edge(float2 p) { float2 q = abs(p) - size / 2 + radius; return length(max(q, 0)) + min(max(q.x, q.y), 0) - radius; }

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float2 p = (uv - .5) * size;
    float d = edge(p);
    float2 n = normalize(float2(edge(p + float2(.5, 0)) - edge(p - float2(.5, 0)), edge(p + float2(0, .5)) - edge(p - float2(0, .5))) + 1e-5);
    float t = saturate(1 + d / depth);
    // Perfil de uma lente convexa: nada no meio, tudo no contorno.
    float bend = 1 - sqrt(saturate(1 - t * t));
    float2 shift = n * bend * strength / size;
    float3 c;
    c.r = tex2D(input, uv - shift * 1.06).r;
    c.g = tex2D(input, uv - shift).g;
    c.b = tex2D(input, uv - shift * .94).b;
    c = lerp(dot(c, float3(.2126, .7152, .0722)).xxx, c, saturation);
    // Luz vinda de cima à esquerda, com reflexo no canto oposto.
    float facing = dot(n, normalize(float2(-.5, -1)));
    float rim = smoothstep(-2.2, -.6, d) * (.25 + .75 * facing * facing);
    c = saturate(c + rim * shine + bend * shine * .12);
    float a = saturate(.5 - d);
    return float4(c * a, a);
}
