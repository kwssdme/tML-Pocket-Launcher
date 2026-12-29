using System;
using System.Collections.Generic;
using MonoMod.RuntimeDetour;
using Newtonsoft.Json.Linq;
using Terraria.GameInput;
using Terraria.Localization;

namespace MobileJoystick;

internal sealed class MobileAssignedKeybinds : MobileSystem
{
    private readonly HashSet<string> assigned = new(StringComparer.Ordinal);
    private readonly HashSet<List<string>> published = new();
    private IDisposable preferencesHook;
    private string touchLabel;
    private string dash;
    private readonly record struct LayoutState(MobileCustomPreset Preset, List<MobileCustomControl> Controls,
        int ControlCount, bool BuiltinWheel, int RegisteredCount, string Culture, PlayerInputProfile Profile);
    private LayoutState? layoutState;

    private delegate Dictionary<string, List<string>> WritePreferences(KeyConfiguration config);

    public override void Load()
    {
        preferencesHook = new Hook(typeof(KeyConfiguration).GetMethod(nameof(KeyConfiguration.WritePreferences)),
            (Func<WritePreferences, KeyConfiguration, Dictionary<string, List<string>>>)WritePhysicalPreferences);
    }

    public override void PostSetupContent() => Refresh();
    public override void PostUpdateInput() => Refresh();

    public override void Unload()
    {
        ClearPublished();
        preferencesHook?.Dispose();
    }

    private static bool IsTouch(string name) => MobileControlsText.IsTouchName(name);
    private static bool IsPhysical(string name) => !string.IsNullOrWhiteSpace(name) && !IsTouch(name)
        && !string.Equals(name, "None", StringComparison.OrdinalIgnoreCase);

    // tML returns copies from WritePreferences. Store only the user's physical bindings, including
    // an explicit None. The saved mobile layout is the source of truth when loading a profile.
    private static Dictionary<string, List<string>> WritePhysicalPreferences(WritePreferences next, KeyConfiguration config)
    {
        var saved = next(config);
        List<string> empty = null;
        foreach (var (name, keys) in saved) {
            if (name.Contains('/') && keys.RemoveAll(IsTouch) > 0 && keys.Count == 0)
                (empty ??= new()).Add(name);
        }
        if (empty != null) foreach (string name in empty) saved.Remove(name);
        return saved;
    }

    private void ClearPublished()
    {
        foreach (var keys in published) keys.RemoveAll(IsTouch);
        published.Clear();
    }

    private void Refresh() => SyncLayout(MobileJoystickConfig.Instance, PlayerInput.CurrentProfile, Language.ActiveCulture.Name);

    private void SyncLayout(MobileJoystickConfig config, PlayerInputProfile profile, string culture)
    {
        if (config == null || profile == null) return;
        var preset = MobileJoystickLayout.GetCustomPreset(config);
        bool builtin = preset == null || preset.UseMobileLayoutPositions;
        var controls = config.EnableMobileControls && !builtin ? preset.Controls : null;
        var state = new LayoutState(preset, controls, controls?.Count ?? 0,
            config.EnableMobileControls && builtin && config.ShowModHotkeyWheel,
            PlayerInput.Triggers.Current.KeyStatus.Count, culture, profile);
        // The editor commits a cloned preset on Apply, including when rebinding in the same slot.
        // A generic dash button advertises its selected mod key only during the dispatch frame.
        string currentDash = MobileDashInput.ModKeyThisFrame;
        if (layoutState != state || dash != currentDash) {
            ClearPublished();
            assigned.Clear();
            dash = currentDash;
            if (dash != null) assigned.Add(dash);
            if (state.BuiltinWheel) assigned.UnionWith(MobileModKeybinds.WheelSlots);
            if (controls != null) foreach (var control in controls) Collect(control);
            touchLabel = MobileControlsText.Format(culture, "Touch");
            // Profile copies made by the native controls screen may contain a previous layout's label.
            foreach (var mode in profile.InputModes.Values)
                foreach (var (name, keys) in mode.KeyStatus)
                    if (name.Contains('/')) keys.RemoveAll(IsTouch);
            layoutState = state;
        }

        // Publishing at the backing profile also serves inlined GetAssignedKeys calls and mods that
        // query KeyStatus directly. Recheck assigned slots because tML can rebind them in place.
        foreach (var mode in profile.InputModes.Values) {
            foreach (var name in assigned) {
                if (!mode.KeyStatus.TryGetValue(name, out var keys)) continue;
                if (keys.Exists(IsPhysical)) {
                    if (keys.RemoveAll(IsTouch) > 0) published.Remove(keys);
                }
                else if (keys.Count == 0 || keys[0] != touchLabel) {
                    keys.RemoveAll(IsTouch);
                    keys.Insert(0, touchLabel);
                    published.Add(keys);
                }
            }
        }
    }

    private void Collect(MobileCustomControl control)
    {
        void Add(string name, int slot) {
            if (name?.Contains('/') != true) return;
            assigned.Add(name);
            if (control.AdditionalKeys(slot) is { } extra)
                foreach (string other in extra) if (other?.Contains('/') == true) assigned.Add(other);
        }
        void AddTrigger(string code, int slot) {
            if (MobileModKeybinds.IsModTrigger(code)) Add(code[8..], slot);
        }
        if (control.Launcher is { } launcher) {
            if (!launcher.Flag("isVisible", true)) return;
            switch (launcher.Type) {
                case "button":
                    AddTrigger(launcher.String("keycode"), -1);
                    break;
                case "joystick" when launcher.String("mode", "KEYBOARD") != "MOUSE" && launcher.Data["joystickKeys"] is JArray directions && directions.Count >= 4:
                    for (int i = 0; i < 4; i++) AddTrigger(directions[i].Value<string>(), i);
                    break;
                case "dpad":
                    for (int i = 0; i < 4; i++) AddTrigger(launcher.String(LauncherControlBindings.DPadFields[i]), i);
                    break;
                case "radialmenu" when launcher.Data["sectors"] is JArray sectors:
                    int count = Math.Min(sectors.Count, (int)launcher.Number("sectorCount", 8));
                    for (int i = 0; i < count; i++) AddTrigger(sectors[i].Value<string>("keycode"), i);
                    break;
            }
        }
        else if (control.Kind == MobileCustomControlKind.Button && control.Action == MobileControlAction.ModKeybind)
            Add(control.ModKeybind, -1);
        else if (control.Kind == MobileCustomControlKind.RadialMenu) {
            int count = Math.Min(control.RadialActions?.Count ?? 0, control.RadialModKeybinds?.Count ?? 0);
            for (int i = 0; i < count; i++)
                if (control.RadialActions[i] == MobileControlAction.ModKeybind) Add(control.RadialModKeybinds[i], i);
        }
    }
}
