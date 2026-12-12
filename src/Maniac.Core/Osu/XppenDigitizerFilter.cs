using Maniac.Core.Geometry;

namespace Maniac.Core.Osu;

public sealed class XppenDigitizerFilter
{
    double reportIntervalMs = 5.0; // default ~200 Hz
    float emaAlpha = 0.80f;
    double accumulatedMs;
    Vec2 latchedRawPos = Vec2.PlayfieldCentre;
    Vec2 filteredPos = Vec2.PlayfieldCentre;
    bool initialized;

    public void ConfigureFromSkill(float skillFactor)
    {
        float s = Math.Clamp(skillFactor, 0f, 1f);
        // low skill: ~133 Hz - 185 Hz | high skill: ~220 Hz - 266 Hz
        float hz = 135f + 131f * s;
        reportIntervalMs = 1000.0 / hz;
        emaAlpha = 0.72f + 0.16f * s;
    }

    public void Reset()
    {
        accumulatedMs = 0.0;
        initialized = false;
    }

    public Vec2 Snap(Vec2 pos)
    {
        latchedRawPos = pos;
        filteredPos = pos;
        accumulatedMs = 0.0;
        initialized = true;
        return filteredPos;
    }

    public Vec2 Step(Vec2 rawPos, double deltaMs)
    {
        if (!initialized || !double.IsFinite(deltaMs) || deltaMs <= 0.0)
            return Snap(rawPos);

        double dt = Math.Min(deltaMs, 65.0);
        accumulatedMs += dt;

        if (accumulatedMs >= reportIntervalMs)
        {
            int packets = Math.Max(1, (int)(accumulatedMs / reportIntervalMs));
            accumulatedMs = packets > 1 ? 0.0 : (accumulatedMs - reportIntervalMs);
            latchedRawPos = rawPos;

            float alpha = packets > 1
                ? 1f - MathF.Pow(1f - emaAlpha, packets)
                : emaAlpha;
            filteredPos = Vec2.Lerp(filteredPos, latchedRawPos, alpha);
        }

        return filteredPos;
    }
}
