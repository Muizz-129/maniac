using Maniac.Core.Geometry;

namespace Maniac.Core.Osu;

public sealed class TabletNibAndWristMechanics
{
    // Sudut paksi ayunan pergelangan tangan kanan (~ -33.2 deg, selari dengan HumanHandBiomechanics)
    const float WristAxisRad = -0.58f;
    static readonly float CosWrist = MathF.Cos(WristAxisRad);
    static readonly float SinWrist = MathF.Sin(WristAxisRad);

    float skillFactor = 0.57f;
    float cornerCooldownMs;
    Vec2 lastCornerDir = new Vec2(0, 0);

    public void ConfigureFromSkill(float skill)
    {
        skillFactor = Math.Clamp(skill, 0f, 1f);
    }

    public void Reset()
    {
        cornerCooldownMs = 0f;
        lastCornerDir = new Vec2(0, 0);
    }

    public void TickCooldown(float deltaMs)
    {
        if (cornerCooldownMs > 0f && deltaMs > 0f)
            cornerCooldownMs = Math.Max(0f, cornerCooldownMs - deltaMs);
    }

    /// <summary>
    /// Mengira pecutan spring-peredam 2x2 tak simetri (ayunan pergelangan tangan vs lenturan jari)
    /// berserta gandingan lengkungan anatomi pergelangan tangan.
    /// </summary>
    public Vec2 ComputeAnisotropicSpringAccel(
        float k,
        float c,
        float errX,
        float errY,
        float velX,
        float velY,
        float segDist)
    {
        // Skill rendah: perbezaan kekakuan pergelangan tangan & jari lebih ketara
        // Skill tinggi: koordinasi jari-pergelangan tangan lebih seimbang dan tegang
        float wristStiffScale = 0.93f + 0.04f * skillFactor;
        float fingerStiffScale = 1.09f - 0.05f * skillFactor;

        float wristDampScale = 1.03f - 0.02f * skillFactor;
        float fingerDampScale = 0.96f + 0.03f * skillFactor;

        float c2 = CosWrist * CosWrist;
        float s2 = SinWrist * SinWrist;
        float cs = CosWrist * SinWrist;

        float kxx = k * (wristStiffScale * c2 + fingerStiffScale * s2);
        float kyy = k * (wristStiffScale * s2 + fingerStiffScale * c2);
        float kxy = k * (wristStiffScale - fingerStiffScale) * cs;

        float cxx = c * (wristDampScale * c2 + fingerDampScale * s2);
        float cyy = c * (wristDampScale * s2 + fingerDampScale * c2);
        float cxy = c * (wristDampScale - fingerDampScale) * cs;

        float ax = (kxx * errX + kxy * errY) - (cxx * velX + cxy * velY);
        float ay = (kxy * errX + kyy * errY) - (cxy * velX + cyy * velY);

        // Gandingan lengkungan semula jadi mengikut jejari pangkal pergelangan tangan
        float pivotWeight = Math.Clamp((segDist - 45f) / 170f, 0f, 1f);
        if (pivotWeight > 0.01f)
        {
            float coupling = (0.042f - 0.024f * skillFactor) * pivotWeight;
            float wristProj = errX * CosWrist + errY * SinWrist;
            float perpX = -SinWrist;
            float perpY = CosWrist;

            ax += perpX * (k * wristProj * coupling);
            ay += perpY * (k * wristProj * coupling);
        }

        return new Vec2(ax, ay);
    }

    /// <summary>
    /// Mengenakan geseran statik (stick) apabila mata pen hampir pegun dan geseran kinetik (slip)
    /// semasa pen bergerak supaya hentian terasa padat atas permukaan tablet.
    /// </summary>
    public Vec2 ApplyNibStickSlip(
        Vec2 velocity,
        Vec2 drivingAccel,
        float stepMs,
        bool allowStaticStick,
        float frictionScale = 1.0f)
    {
        if (stepMs <= 0f || frictionScale <= 0f)
            return velocity;

        float vx = velocity.X + drivingAccel.X * stepMs;
        float vy = velocity.Y + drivingAccel.Y * stepMs;
        float speed = MathF.Sqrt(vx * vx + vy * vy);
        float driveMag = MathF.Sqrt(drivingAccel.X * drivingAccel.X + drivingAccel.Y * drivingAccel.Y);

        // Ambang statik & seretan kinetik dilaras mengikut tahap Skill
        float stickSpeedThreshold = (0.034f - 0.019f * skillFactor) * frictionScale;
        float staticBreakAccel = (0.0062f - 0.0037f * skillFactor) * frictionScale;
        float kineticDecel = (0.0031f - 0.0017f * skillFactor) * frictionScale;

        // Fasa 1: Geseran statik (mata pen melekat seketika bila daya spring belum cukup kuat)
        if (allowStaticStick && speed < stickSpeedThreshold && driveMag < staticBreakAccel)
        {
            float settle = Math.Clamp(1f - 0.45f * stepMs, 0f, 1f);
            float sx = vx * settle;
            float sy = vy * settle;
            if (sx * sx + sy * sy < 1e-6f)
                return new Vec2(0, 0);
            return new Vec2(sx, sy);
        }

        // Fasa 2: Geseran kinetik melawan arah pergerakan pen
        if (speed > 1e-5f)
        {
            float drop = Math.Min(speed, kineticDecel * stepMs);
            float keepRatio = (speed - drop) / speed;
            return new Vec2(vx * keepRatio, vy * keepRatio);
        }

        return new Vec2(vx, vy);
    }

    /// <summary>
    /// Menyuntik impuls halaju (velocity kick) sekali apabila pen memasuki bucu tajam slider
    /// supaya jisim pen terlajak secara inersia dan berpatah balik secara fizik.
    /// </summary>
    public Vec2 ConsumeCornerVelocityKick(Vec2 rawCornerImpulse, float deltaMs)
    {
        TickCooldown(deltaMs);

        float mag = MathF.Sqrt(rawCornerImpulse.X * rawCornerImpulse.X + rawCornerImpulse.Y * rawCornerImpulse.Y);
        if (mag < 1e-4f)
            return new Vec2(0, 0);

        Vec2 dir = new Vec2(rawCornerImpulse.X / mag, rawCornerImpulse.Y / mag);
        float alignment = dir.X * lastCornerDir.X + dir.Y * lastCornerDir.Y;

        // Elak tendangan berulang pada bucu yang sama berturut-turut dalam selang masa singkat
        if (cornerCooldownMs > 0f && alignment > 0.65f)
            return new Vec2(0, 0);

        lastCornerDir = dir;
        cornerCooldownMs = 55f;

        // Skill tinggi mampu kawal inersia bucu dengan lebih kemas
        float skillDamp = 1.15f - 0.42f * skillFactor;
        return new Vec2(rawCornerImpulse.X * skillDamp, rawCornerImpulse.Y * skillDamp);
    }
}
