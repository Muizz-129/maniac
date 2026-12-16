using Maniac.Core.Osu;

namespace Maniac.Plugin.Ui;

static class RelaxSliderLayout
{
    public const string CursorGroupName = "Aim & Cursor";

    public static bool IsCursorOnlyField(OsuHumanField spec) =>
        spec.Group == CursorGroupName;

    public static void ApplyRelaxState(OsuHumanSliderBinding[] bindings, bool relaxActive)
    {
        for (int i = 0; i < bindings.Length; i++)
        {
            bool enabled = !relaxActive || !IsCursorOnlyField(bindings[i].Spec);
            bindings[i].Row.SetEnabled(enabled);
        }
    }
}
