using Maniac.Core.Geometry;
using Maniac.Core.Input;

namespace Maniac.Core.Osu;

public interface IMousePositionProvider
{
    bool TryGetMousePosition(out Vec2 pos);
}

public sealed class OsuDriver
{
    public const float SpinRadius = 50;
    public const float SpinRadPerMs = 0.036f;

    public bool HumanizeCursor { get; set; } = true;
    public bool FreeCursorWhenIdle { get; set; } = true;

    float cursorArc = 0.12f;
    float overshootPx = 8.2f;
    float spinRadPerMs = SpinRadPerMs;

    OsuPlayPlan? plan;
    int noteCursor;
    int buttonCursor;
    int applied;
    int lastingIndex = -1;
    double lastTime = double.NegativeInfinity;
    bool playing;
    readonly int[] holdCount = new int[2];
    readonly bool[] held = new bool[2];
    float lastX = Vec2.PlayfieldCentre.X;
    float lastY = Vec2.PlayfieldCentre.Y;
    Vec2 idleAnchor = Vec2.PlayfieldCentre;
    bool hasIdleAnchor;

    public int Applied => applied;
    public int Total => plan?.Notes.Length ?? 0;

    public void ApplyParams(OsuHumanParams p)
    {
        cursorArc = (float)p.CursorArc;
        overshootPx = (float)p.Overshoot;
        spinRadPerMs = p.SpinRadPerMs;
    }

    public void Load(OsuPlayPlan playPlan)
    {
        plan = playPlan;
        noteCursor = 0;
        buttonCursor = 0;
        applied = 0;
        lastingIndex = -1;
        lastTime = double.NegativeInfinity;
        playing = false;
        Array.Clear(holdCount);
        Array.Clear(held);
        lastX = Vec2.PlayfieldCentre.X;
        lastY = Vec2.PlayfieldCentre.Y;
        idleAnchor = Vec2.PlayfieldCentre;
        hasIdleAnchor = false;
    }

    public void Unload(IInputSink sink)
    {
        ReleaseButtons(sink);
        plan = null;
        noteCursor = 0;
        buttonCursor = 0;
        applied = 0;
        lastingIndex = -1;
        lastTime = double.NegativeInfinity;
        playing = false;
        hasIdleAnchor = false;
    }

    public void Tick(double time, IInputSink sink, bool play)
    {
        var current = plan;
        if (current == null)
            return;

        bool seeked = time + 1 < lastTime;
        lastTime = time;
        if (!play)
        {
            playing = false;
            ReleaseButtons(sink);
            CaptureLiveMouse(sink);
            return;
        }

        if (!playing || seeked)
            Seek(current, time, sink);

        playing = true;
        AdvanceNotes(current, time);
        applied = noteCursor;
        if (TryGetPosition(current, time, sink, out Vec2 pos))
        {
            hasIdleAnchor = false;
            lastX = pos.X;
            lastY = pos.Y;
            sink.MoveMouse(pos.X, pos.Y);
        }
        AdvanceButtons(current, time, sink);
    }

    public void SnapTo(double time, IInputSink sink, bool play)
    {
        var current = plan;
        if (current == null)
            return;

        lastTime = time;
        playing = play;
        Seek(current, time, sink);
        AdvanceNotes(current, time);
        applied = noteCursor;
        if (!play)
        {
            CaptureLiveMouse(sink);
            return;
        }

        if (TryGetPosition(current, time, sink, out Vec2 pos))
        {
            hasIdleAnchor = false;
            lastX = pos.X;
            lastY = pos.Y;
            sink.MoveMouse(pos.X, pos.Y);
        }
        SyncButton(sink, 0);
        SyncButton(sink, 1);
    }

    void CaptureLiveMouse(IInputSink sink)
    {
        if (sink is IMousePositionProvider provider && provider.TryGetMousePosition(out Vec2 live))
        {
            idleAnchor = live;
            hasIdleAnchor = true;
        }
    }

    void Seek(OsuPlayPlan current, double time, IInputSink sink)
    {
        ReleaseButtons(sink);
        noteCursor = 0;
        buttonCursor = 0;
        lastingIndex = -1;
        AdvanceNotes(current, time);
        while (buttonCursor < current.ButtonEvents.Length && current.ButtonEvents[buttonCursor].Time <= time)
        {
            ref readonly var e = ref current.ButtonEvents[buttonCursor];
            if (e.Down)
                holdCount[e.Button]++;
            else if (holdCount[e.Button] > 0)
                holdCount[e.Button]--;
            buttonCursor++;
        }
    }

    void AdvanceNotes(OsuPlayPlan current, double time)
    {
        var notes = current.Notes;
        while (noteCursor < notes.Length && notes[noteCursor].Start <= time)
        {
            if (notes[noteCursor].IsLasting)
                lastingIndex = noteCursor;
            noteCursor++;
        }

        if (lastingIndex >= 0 && time > notes[lastingIndex].End)
            lastingIndex = -1;
    }

    void AdvanceButtons(OsuPlayPlan current, double time, IInputSink sink)
    {
        var events = current.ButtonEvents;
        while (buttonCursor < events.Length && events[buttonCursor].Time <= time)
        {
            ref readonly var e = ref events[buttonCursor];
            if (e.Down)
                holdCount[e.Button]++;
            else if (holdCount[e.Button] > 0)
                holdCount[e.Button]--;
            buttonCursor++;
        }

        SyncButton(sink, 0);
        SyncButton(sink, 1);
    }

    void SyncButton(IInputSink sink, int button)
    {
        bool want = holdCount[button] > 0;
        if (held[button] == want)
            return;
        held[button] = want;
        if (want)
            sink.Press(button);
        else
            sink.Release(button);
    }

    void ReleaseButtons(IInputSink sink)
    {
        holdCount[0] = 0;
        holdCount[1] = 0;
        if (held[0])
        {
            held[0] = false;
            sink.Release(0);
        }

        if (held[1])
        {
            held[1] = false;
            sink.Release(1);
        }
    }

    bool TryGetPosition(OsuPlayPlan current, double time, IInputSink sink, out Vec2 pos)
    {
        var notes = current.Notes;
        if (notes.Length == 0)
        {
            pos = Vec2.PlayfieldCentre;
            return false;
        }

        if (lastingIndex >= 0)
        {
            ref readonly var lasting = ref notes[lastingIndex];
            if (time <= lasting.End)
            {
                pos = Follow(current, in lasting, time, HumanizeCursor, spinRadPerMs);
                return true;
            }
        }

        int prev = noteCursor - 1;
        double prevDoneTime = double.NegativeInfinity;

        if (prev >= 0)
        {
            ref readonly var prevNote = ref notes[prev];
            if (prevNote.IsLasting)
            {
                prevDoneTime = prevNote.End;
            }
            else
            {
                double gapToNext = noteCursor < notes.Length
                    ? Math.Max(0, notes[noteCursor].Start - prevNote.Start)
                    : OsuPlanBuilder.KeyUpDelay;
                double pause = Math.Min(OsuPlanBuilder.KeyUpDelay, gapToNext * 0.35);
                prevDoneTime = prevNote.Start + pause;

                if (time <= prevDoneTime)
                {
                    if (!HumanizeCursor)
                    {
                        pos = prevNote.StartPos;
                        return true;
                    }

                    Vec2 origin = prev >= 1 ? notes[prev - 1].EndPos : (hasIdleAnchor ? idleAnchor : Vec2.PlayfieldCentre);
                    float dx = prevNote.StartPos.X - origin.X;
                    float dy = prevNote.StartPos.Y - origin.Y;
                    float dist = MathF.Sqrt(dx * dx + dy * dy);
                    Vec2 tremor = MicroTremor(time, prev);
                    if (dist > 1f && pause > 0.5)
                    {
                        float elapsed = (float)((time - prevNote.Start) / pause);
                        float drift = MathF.Sin(Math.Clamp(elapsed, 0f, 1f) * MathF.PI) * Math.Min(3.5f, dist * 0.02f);
                        pos = prevNote.StartPos + new Vec2((dx / dist) * drift, (dy / dist) * drift) + tremor;
                        return true;
                    }

                    pos = prevNote.StartPos + tremor;
                    return true;
                }
            }
        }

        if (noteCursor >= notes.Length)
        {
            if (FreeCursorWhenIdle)
            {
                CaptureLiveMouse(sink);
                pos = hasIdleAnchor ? idleAnchor : (prev >= 0 ? notes[prev].EndPos : Vec2.PlayfieldCentre);
                return false;
            }

            pos = prev >= 0 ? notes[prev].EndPos : Vec2.PlayfieldCentre;
            return true;
        }

        ref readonly var next = ref notes[noteCursor];
        double departTime = Math.Max(next.MoveStart, prevDoneTime);
        if (departTime >= next.Start - 1.0)
            departTime = prevDoneTime < next.Start ? prevDoneTime : next.Start - 1.0;

        if (time < departTime || next.Start <= departTime)
        {
            if (FreeCursorWhenIdle)
            {
                CaptureLiveMouse(sink);
                pos = hasIdleAnchor ? idleAnchor : (prev >= 0 ? notes[prev].EndPos : Vec2.PlayfieldCentre);
                return false;
            }

            pos = prev >= 0 ? notes[prev].EndPos : Vec2.PlayfieldCentre;
            return true;
        }

        Vec2 from = hasIdleAnchor
            ? idleAnchor
            : (prev >= 0 ? notes[prev].EndPos : Vec2.PlayfieldCentre);

        double moveDuration = next.Start - departTime;
        float rawT = (float)((time - departTime) / moveDuration);
        rawT = Math.Clamp(rawT, 0f, 1f);

        if (!HumanizeCursor)
        {
            float tLinear = 1f - (1f - rawT) * (1f - rawT);
            pos = Vec2.Lerp(from, next.StartPos, tLinear);
            return true;
        }

        pos = MoveCurved(from, next.StartPos, rawT, moveDuration, time, noteCursor, cursorArc, overshootPx);
        return true;
    }

    static Vec2 MoveCurved(
        Vec2 from,
        Vec2 to,
        float rawT,
        double moveDurationMs,
        double time,
        int seedIndex,
        float arcFactor,
        float maxOvershoot)
    {
        float dx = to.X - from.X;
        float dy = to.Y - from.Y;
        float dist = MathF.Sqrt(dx * dx + dy * dy);

        float smooth = rawT * rawT * (3f - 2f * rawT);
        float easeOut = 1f - (1f - rawT) * (1f - rawT);
        float t = smooth * 0.45f + easeOut * 0.55f;
        float tremorScale = 1f - 0.55f * (rawT * rawT);
        Vec2 tremor = MicroTremor(time, seedIndex) * tremorScale;

        if (dist < 2f)
            return Vec2.Lerp(from, to, t) + tremor;

        uint h = (uint)(seedIndex * 747796405 + 2891336453);
        h = ((h >> 16) ^ h) * 0x45d9f3b;
        float r1 = ((h & 0xFFFF) / 32768f) - 1f;
        float r2 = (((h >> 16) & 0xFFFF) / 65535f);

        float perpX = -dy / dist;
        float perpY = dx / dist;

        float arcSign = (seedIndex & 1) == 0 ? 1f : -1f;
        if (MathF.Abs(r1) > 0.65f)
            arcSign = -arcSign;
        float arcMag = dist * arcFactor * (0.65f + 0.70f * MathF.Abs(r1)) * arcSign;
        float speed = dist / (float)Math.Max(45.0, moveDurationMs);
        float speedFactor = Math.Clamp((speed - 0.45f) / 1.4f, 0.35f, 1.45f);
        float overshoot = dist > 95f && maxOvershoot > 0f
            ? Math.Min(maxOvershoot * 1.9f, (dist - 95f) * (maxOvershoot / 140f) * speedFactor * (0.35f + 0.65f * r2))
            : 0f;
        float alongFactor = 0.52f + (overshoot / dist);

        Vec2 control = new Vec2(
            from.X + dx * alongFactor + perpX * arcMag,
            from.Y + dy * alongFactor + perpY * arcMag);

        float inv = 1f - t;
        return from * (inv * inv) + control * (2f * inv * t) + to * (t * t) + tremor;
    }

    static Vec2 MicroTremor(double time, int seed)
    {
        float phase = seed * 1.73f;
        float t = (float)time;
        float x = 0.42f * MathF.Sin(t * 0.023f + phase)
                + 0.28f * MathF.Sin(t * 0.051f + phase * 1.7f)
                + 0.16f * MathF.Cos(t * 0.089f + phase * 0.6f);
        float y = 0.42f * MathF.Cos(t * 0.019f + phase * 1.3f)
                + 0.28f * MathF.Sin(t * 0.047f + phase * 0.9f)
                + 0.16f * MathF.Cos(t * 0.083f + phase * 2.1f);
        return new Vec2(x, y);
    }

    public static Vec2 Follow(OsuPlayPlan plan, in OsuNote note, double time) =>
        Follow(plan, in note, time, humanize: false, SpinRadPerMs);

    public static Vec2 Follow(OsuPlayPlan plan, in OsuNote note, double time, bool humanize, float radPerMs = SpinRadPerMs)
    {
        if (note.Kind == OsuNoteKind.Spinner)
        {
            double elapsed = Math.Clamp(time, note.Start, note.End) - note.Start;

            if (!humanize)
            {
                float rawAngle = (float)(elapsed * radPerMs);
                return note.StartPos + new Vec2(MathF.Cos(rawAngle), MathF.Sin(rawAngle)) * SpinRadius;
            }

            double ramp = Math.Min(elapsed, 180.0);
            double effectiveElapsed = (ramp * ramp) / (2.0 * 180.0) + Math.Max(0.0, elapsed - 180.0);
            double fatigue = elapsed > 2000.0 ? 1.0 - Math.Min(0.14, (elapsed - 2000.0) * 0.00003) : 1.0;
            float angle = (float)(effectiveElapsed * radPerMs * fatigue);

            float radX = SpinRadius * (1.06f + 0.12f * MathF.Sin((float)(elapsed * 0.0043)));
            float radY = SpinRadius * (0.92f + 0.12f * MathF.Cos((float)(elapsed * 0.0037)));
            float driftX = 3.5f * MathF.Sin((float)(elapsed * 0.0029)) + 1.2f * MathF.Cos((float)(elapsed * 0.0071));
            float driftY = 3.5f * MathF.Cos((float)(elapsed * 0.0031)) + 1.2f * MathF.Sin((float)(elapsed * 0.0067));

            return note.StartPos + new Vec2(
                MathF.Cos(angle) * radX + driftX,
                MathF.Sin(angle) * radY + driftY);
        }

        if (note.Kind == OsuNoteKind.Slider && note.PathLength > 1 && note.End > note.Start)
        {
            double progress = Math.Clamp((time - note.Start) / (note.End - note.Start), 0, 1);
            float f = (float)progress * (note.PathLength - 1);
            int i = (int)f;
            Vec2 pos = i >= note.PathLength - 1
                ? plan.PathPoints[note.PathStart + note.PathLength - 1]
                : Vec2.Lerp(
                    plan.PathPoints[note.PathStart + i],
                    plan.PathPoints[note.PathStart + i + 1],
                    f - i);

            if (!humanize)
                return pos;

            float wobbleX = 1.4f * MathF.Sin((float)(time * 0.017)) + 0.65f * MathF.Cos((float)(time * 0.039));
            float wobbleY = 1.4f * MathF.Cos((float)(time * 0.013)) + 0.65f * MathF.Sin((float)(time * 0.033));
            return pos + new Vec2(wobbleX, wobbleY);
        }

        return note.StartPos;
    }
}
