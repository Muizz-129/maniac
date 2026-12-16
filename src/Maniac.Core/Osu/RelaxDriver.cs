using Maniac.Core.Input;

namespace Maniac.Core.Osu;

public sealed class RelaxDriver
{
    OsuPlayPlan? plan;
    int noteCursor;
    int buttonCursor;
    int applied;
    double lastTime = double.NegativeInfinity;
    bool playing;
    readonly int[] holdCount = new int[2];
    readonly bool[] held = new bool[2];

    public int Applied => applied;
    public int Total => plan?.Notes.Length ?? 0;

    public void Load(OsuPlayPlan playPlan)
    {
        plan = playPlan;
        noteCursor = 0;
        buttonCursor = 0;
        applied = 0;
        lastTime = double.NegativeInfinity;
        playing = false;
        Array.Clear(holdCount);
        Array.Clear(held);
    }

    public void Unload(IInputSink sink)
    {
        ReleaseButtons(sink);
        plan = null;
        noteCursor = 0;
        buttonCursor = 0;
        applied = 0;
        lastTime = double.NegativeInfinity;
        playing = false;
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
            return;
        }

        if (!playing || seeked)
            Seek(current, time, sink);

        playing = true;
        AdvanceNotes(current, time);
        applied = noteCursor;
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
            return;

        SyncButton(sink, 0);
        SyncButton(sink, 1);
    }

    void Seek(OsuPlayPlan current, double time, IInputSink sink)
    {
        ReleaseButtons(sink);
        noteCursor = 0;
        buttonCursor = 0;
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
            noteCursor++;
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
}
