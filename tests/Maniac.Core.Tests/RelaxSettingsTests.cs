using Maniac.Core.Geometry;
using Maniac.Core.Input;
using Maniac.Core.Osu;
using Maniac.Core.Settings;
using Xunit;

namespace Maniac.Core.Tests.Settings;

public sealed class RelaxSettingsTests
{
    [Fact]
    public void Sanitize_WhenRelaxModeEnabled_DisablesCursorModesAndPhysics()
    {
        var settings = new ManiacSettings
        {
            Osu = new OsuSettings
            {
                RelaxMode = true,
                DanserMode = true,
                HumanizeCursor = true,
                ShowPhysics = true,
            },
        };

        var sanitized = SettingsStore.Sanitize(settings);

        Assert.True(sanitized.Osu.RelaxMode);
        Assert.False(sanitized.Osu.DanserMode);
        Assert.False(sanitized.Osu.HumanizeCursor);
        Assert.False(sanitized.Osu.ShowPhysics);
    }

    [Fact]
    public void RelaxDriver_TapsButtonsWithoutMovingMouse()
    {
        var notes = new[]
        {
            new OsuNote(1000, 1000, 600, 800, new Vec2(100, 100), new Vec2(100, 100), OsuNoteKind.Circle, 0, 0, 0),
            new OsuNote(1100, 1100, 600, 900, new Vec2(200, 200), new Vec2(200, 200), OsuNoteKind.Circle, 1, 0, 0),
        };
        var events = new[]
        {
            new OsuButtonEvent(1000, button: 0, down: true),
            new OsuButtonEvent(1040, button: 0, down: false),
            new OsuButtonEvent(1100, button: 1, down: true),
            new OsuButtonEvent(1140, button: 1, down: false),
        };

        var plan = new OsuPlayPlan(notes, [], events);
        var driver = new RelaxDriver();
        var sink = new RecordingSink();

        driver.Load(plan);
        driver.Tick(1000, sink, play: true);
        driver.Tick(1050, sink, play: true);
        driver.Tick(1100, sink, play: true);
        driver.Tick(1150, sink, play: true);

        Assert.Equal(2, driver.Applied);
        Assert.Equal(0, sink.MouseMoves);
        Assert.Equal(["+0", "-0", "+1", "-1"], sink.Actions);
    }

    sealed class RecordingSink : IInputSink
    {
        public readonly List<string> Actions = [];
        public int MouseMoves { get; private set; }

        public void Press(int action) => Actions.Add($"+{action}");
        public void Release(int action) => Actions.Add($"-{action}");
        public void MoveMouse(float x, float y) => MouseMoves++;
        public void ReleaseHeld() { }
    }
}
