using MobileJoystick;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Terraria.UI;
using Game = Terraria.Main;
using Terraria.ID;

int checks = 0;
void Check(bool success, string message)
{
    if (!success) throw new InvalidOperationException(message);
    checks++;
}

foreach (var locale in new[] { "en-US", "zh-Hans", "ru-RU", "es-ES", "pt-BR" })
{
    var label = MobileControlsText.Format(locale, "Touch");
    foreach (var key in new[] { "FargoLayoutName", "FargoTextures" }) {
        var value = MobileControlsText.Format(locale, key);
        Check(value.Contains("Fargo") && value != key && (locale == "en-US" || value != MobileControlsText.Format("en-US", key)),
            $"Localized {key} for {locale}");
    }
    var padLabel = MobileControlsText.Format(locale, "ToggleTouchpad");
    Check(padLabel != "ToggleTouchpad" && (locale == "en-US" || padLabel != MobileControlsText.Format("en-US", "ToggleTouchpad")),
        $"Localized pad switch for {locale}");
    Check(!string.IsNullOrWhiteSpace(label) && MobileControlsText.IsTouchName(label), $"Recognize the {locale} touch binding");
    var message = MobileControlsText.Format(locale, "TextureMissingFile", "sample.png");
    Check(message.Contains("sample.png") && (locale == "en-US" || message != MobileControlsText.Format("en-US", "TextureMissingFile", "sample.png")),
        $"Format texture diagnostics in {locale}");
}

Check(SteamFriendLobbies.IsTmlLobby(1281930, 42), "Show tModLoader friend lobbies");
Check(!SteamFriendLobbies.IsTmlLobby(105600, 42), "Reject vanilla Terraria friend lobbies");
Check(!SteamFriendLobbies.IsTmlLobby(1281930, 0), "A running game alone is not a lobby");

Check(!MobileTouchInput.SelectHardware(false, false), "A virtual key or wheel cannot activate hardware input");
Check(!MobileTouchInput.SelectHardware(true, true), "Keep the touch owner until its last release is delivered");
Check(MobileTouchInput.SelectHardware(true, false), "Hand off to the hardware mouse after the last contact");
Check(!MobileJoystickInput.PreferNativeInterface(false, false, true), "Virtual input keeps the touch UI");
Check(MobileJoystickInput.PreferNativeInterface(false, true, true), "Physical keyboard and mouse restore the native UI");
Check(!MobileJoystickInput.PreferNativeInterface(false, true, false), "Preserve the user's auto-hide opt-out");
Check(MobileJoystickInput.PreferNativeInterface(true, false, false)
    && MobileJoystickInput.PreferNativeInterface(true, true, true), "Gamepad navigation always uses the native UI");
var rawMouse = new MouseState(300, 400, 120, ButtonState.Pressed, default, default, default, ButtonState.Pressed);
var wheel = MobileMouseButtons.WithWheelOffset(rawMouse, 240);
Check(wheel.ScrollWheelValue == 360 && rawMouse.ScrollWheelValue == 120 && wheel.X == 300 && wheel.Y == 400
    && wheel.LeftButton == ButtonState.Pressed && wheel.XButton2 == ButtonState.Pressed,
    "Virtual scrolling affects only the published wheel counter");
Check(MobileMouseButtons.WithWheelOffset(wheel, -240) == rawMouse, "Virtual wheel offsets are reversible");

var oldProfile = JsonConvert.DeserializeObject<MobileJoystickConfig>(
    """{"EnableTouchInput":false,"EnableMouseFallback":true,"ShowMouseCursor":true,"LauncherActiveLayoutPack":"custom","EnablePinchZoom":false}""");
var savedProfile = JObject.FromObject(oldProfile);
Check(new[] { "EnableTouchInput", "EnableMouseFallback", "ShowMouseCursor" }.All(key => !savedProfile.ContainsKey(key)),
    "Retired input switches must not round-trip as extension data");
Check(!oldProfile.EnablePinchZoom && oldProfile.ActiveLayoutPackId == "custom", "Keep unrelated settings and launcher fields");
var actions = JsonConvert.DeserializeObject<MobileControlAction[]>("""[35,36,"TogglePointerMode",37,"ShowKeyboard",48]""");
Check(actions.SequenceEqual(new[] { MobileControlAction.MapAlphaCycle, MobileControlAction.Unbound, MobileControlAction.Unbound,
    MobileControlAction.PerformanceDisplay, MobileControlAction.ShowKeyboard, MobileControlAction.EditCurrentPage }),
    "Retired shortcuts become unbound without renumbering later actions");
Check(JsonConvert.SerializeObject(actions) == "[35,22,22,37,38,48]", "Continue saving numeric action IDs");

var plan = new ControlLayerPlan();
var craft = new ModUiTarget("MagicStorage", "MagicStorage: StorageAccess", "MagicStorage.UI.States.CraftingUIState");
var store = craft with { Window = "MagicStorage.UI.States.StorageUIState" };
var first = new ModUiTarget("OtherMod", "NONE", "OtherMod.RecipeWindow");
var second = new ModUiTarget("AnotherMod", "NONE", "AnotherMod.StatWindow");
var raw = new ModUiTarget("NoLayoutAdapter", "Custom panel");
var logic = new ModUiTarget("MagicStorage", "MagicStorage: UI Panel Logic");
plan.Observe(0, logic, includeInAll: false);
plan.Observe(4, craft);
plan.Observe(5, first);
plan.Observe(7, second);
plan.Observe(9, raw);
plan.Place("jump", new(true), false);
plan.Place("stick", new(false), false);
plan.Place("aim", new(false, first), false);
plan.Place("wheel", new(true, craft), false);
plan.Place("overlay", new(false, second), false);
plan.Place("unused", new(false, store), false);
plan.Place("raw", new(true, raw), false);
plan.Place("normal", null, false);
Check(plan.Gaps.SequenceEqual(new[] { 4, 5, 7, 10 }), "Only distinct gaps create passes");
Check(plan.GapFor("stick") == 4 && plan.GapFor("jump") == 10, "Global placement skips early bookkeeping");
Check(plan.GapFor("wheel") == plan.GapFor("aim"), "Adjacent windows share the same pass");
Check(plan.OrderFor("wheel", 100) == 6 && plan.OrderFor("overlay", 100) == 9, "Touch order includes previous inserted passes");
Check(plan.OrderFor("raw", 100) == 13, "A mod without an editor adapter is individually selectable");
Check(plan.GapFor("normal") == -1 && plan.GapFor(null) == -1, "Legacy controls retain the default pass");
Check(plan.GapFor("unused") == -1, "Another window on the same layer is not a match");
Check(plan.GapFor("aim") != plan.GapFor("overlay"), "Same layer name in different mods");
plan.Clear();
plan.Observe(2, store);
plan.Place("wheel", new(true, craft), false);
plan.Place("upper", new(true), true);
Check(plan.Gaps.Count == 0 && plan.OrderFor("wheel", 99) == 99, "Closed target falls back and final HUD is not duplicated");
plan.Clear();
plan.Observe(12, craft);
plan.Place("wheel", new(false, craft), true);
Check(plan.GapFor("wheel") == 12, "Reopening follows the new layer order");
plan.Clear();
plan.Place("stick", new(false), true);
Check(plan.GapFor("stick") == -1, "Missing mods leave the HUD usable");

plan.Clear();
plan.Observe(9, craft);
plan.SetPriority(MobilePanelPriority.Smart, true, 6);
plan.Place("pinned", new(true), true);
plan.Place("manual", new(false, craft), true);
plan.Place("missing", new(false, store), true);
Check(plan.GapFor(null) == 6 && plan.GapFor("default") == 6, "Smart controls precede the bag and panels");
Check(plan.GapFor("pinned") == -1 && plan.OrderFor("pinned", 123) == 123, "Explicit foreground wins");
Check(plan.OrderFor("manual", 99) == 10 && !plan.FollowsPriority("manual"), "Manual window placement remains independent");
Check(plan.GapFor("missing") == 6 && plan.FollowsPriority("missing"), "A closed target follows global priority");
plan.Clear();
plan.Observe(3, raw);
plan.SetPriority(MobilePanelPriority.Smart, false, -1);
Check(plan.Gaps.Count == 0, "Smart mode leaves combat alone");
plan.SetPriority(MobilePanelPriority.Panels, false, -1);
Check(plan.GapFor(null) == 3, "Panel priority also applies outside the inventory");
plan.Clear();
plan.Observe(3, raw);
plan.SetPriority(MobilePanelPriority.Controls, true, 6);
Check(plan.Gaps.Count == 0, "Controls first keeps the existing top pass");
var defaults = JsonConvert.DeserializeObject<MobileJoystickConfig>("{}");
Check(defaults.PanelPriority == MobilePanelPriority.Smart && defaults.HideCoveredControls && defaults.RestoreCoveredControls,
    "Existing profiles opt into smart coverage without layout changes");
Check(JsonConvert.DeserializeObject<MobileJoystickConfig>("{\"PanelPriority\":999}").PanelPriority == MobilePanelPriority.Smart,
    "Unknown priorities fall back safely");

var original = new MobileCustomPreset { Name = "Test", Controls = [
    new() { Id = "a", Kind = MobileCustomControlKind.Button, Action = MobileControlAction.Heal, ShowInInventory = true },
    new() { Id = "b", Kind = MobileCustomControlKind.Joystick, ShowInInventory = false, ModUiLayer = new(true) }
] };
var history = new MobileControlEditorHistory(original);
original.Controls[0].ModUiLayer = new(false, craft);
history.Record(original);
Check(history.Undo().Controls[0].ModUiLayer == null, "Undo restores the original layer");
Check(history.Redo().Controls[0].ModUiLayer == new ModUiLayerPreference(false, craft), "Redo restores a window");
var loaded = JsonConvert.DeserializeObject<MobileCustomPreset>(JsonConvert.SerializeObject(history.Current));
MobileCustomControls.Validate(loaded);
Check(loaded.Controls[0].ModUiLayer == new ModUiLayerPreference(false, craft), "Window choice survives save and validation");
Check(loaded.Controls[1].ModUiLayer == new ModUiLayerPreference(true) && loaded.Controls[1].ShowInInventory == false,
    "Visibility is independent of global order");
Check(!JsonConvert.SerializeObject(new MobileCustomControl()).Contains("ModUiLayer"), "Old layouts need no migration");
loaded.Controls[0].ModUiLayer = new(false, new ModUiTarget("Missing", " "));
MobileCustomControls.Validate(loaded);
Check(loaded.Controls[0].ModUiLayer == null, "An invalid target cannot silently become a global rule");

var interfaceEditor = new MobileInterfaceLayoutEditor();
var sourceControls = new MobileCustomPreset { Controls = [new() { Id = "interface-control", Kind = MobileCustomControlKind.Button }] };
interfaceEditor.Open(new MobileInterfaceLayoutProfile(), sourceControls);
interfaceEditor.Control("interface-control").ModUiLayer = new(true);
Check(sourceControls.Controls[0].ModUiLayer == null, "Interface editing keeps control changes in a draft");
var simple = new MobileJoystickConfig { ControlLayout = MobileControlLayoutMode.Simple };
try {
    interfaceEditor.Save(simple, () => throw new IOException("Simulated write failure"));
    throw new InvalidOperationException("Expected the save failure to propagate");
}
catch (IOException) {
    Check(simple.InterfaceOverride == null && simple.EditedSimple == null, "Failed writes restore the original automatic layout");
}
interfaceEditor.Save(simple, () => { });
Check(simple.EditedSimple.Controls[0].ModUiLayer == new ModUiLayerPreference(true),
    "Interface editor applies the layer to the selected layout");
interfaceEditor.SetControlLayer("interface-control", null);
interfaceEditor.Undo();
Check(interfaceEditor.Control("interface-control").ModUiLayer == new ModUiLayerPreference(true),
    "Interface editor undo restores a control draft");
interfaceEditor.Redo();
Check(interfaceEditor.Control("interface-control").ModUiLayer == null,
    "Interface editor redo restores the newer control draft");
var automatic = new MobileJoystickConfig { ControlLayout = MobileControlLayoutMode.Advanced };
interfaceEditor.Save(automatic, () => { });
Check(automatic.EditedAdvanced == null, "A HUD-only change preserves automatic button positions");
var otherSlot = new MobileCustomPreset { Name = "Other" };
var customConfig = new MobileJoystickConfig { ControlLayout = MobileControlLayoutMode.Custom,
    ActiveCustomPresetIndex = 1, CustomPresets = [otherSlot, sourceControls] };
interfaceEditor.BeginGesture();
interfaceEditor.Control("interface-control").X = .75f;
interfaceEditor.Save(customConfig, () => { });
Check(customConfig.CustomPresets.Count == 2 && ReferenceEquals(otherSlot, customConfig.CustomPresets[0])
    && customConfig.CustomPresets[1].Controls[0].X == .75f && sourceControls.Controls[0].X != .75f,
    "Moving a control replaces only the active custom slot");
interfaceEditor.Undo();
Check(interfaceEditor.Control("interface-control").X == sourceControls.Controls[0].X, "Undo restores the original button position");
interfaceEditor.Close();

// Directly painted controls need hit geometry even without a saved UI transform.
var layer = new MobileSpriteLayerLayout.LayerState("NoLayoutAdapter", "Custom panel");
layer.Start(null, InterfaceScaleType.UI, controlsOnly: true);
VertexPositionColorTexture Vertex(float x, float y) => new(new Vector3(x, y, 0), Color.White, Vector2.Zero);
VertexPositionColorTexture[] quads = [
    Vertex(10, 10), Vertex(20, 10), Vertex(10, 20), Vertex(20, 20),
    Vertex(40, 10), Vertex(50, 10), Vertex(40, 20), Vertex(50, 20)
];
layer.Submit(quads, Matrix.CreateScale(2), new Rectangle(0, 0, 120, 80));
Check(layer.HitSprite(new Vector2(30, 30)) && layer.HitSprite(new Vector2(90, 30)), "Scaled mod sprites receive the press");
Check(!layer.HitSprite(new Vector2(60, 30)), "The gap between two sprites stays touchable");
Check(quads[0].Position.X == 10 && !layer.DrewPlaced, "Hit observation does not move the mod");
Check(!layer.HasPanel, "Isolated icons do not create inventory panels");
layer.Submit([Vertex(5, 5), Vertex(90, 5), Vertex(5, 50), Vertex(90, 50)], Matrix.Identity, new Rectangle(0, 0, 120, 80));
Check(layer.HasPanel, "A painted panel can receive a drop away from a joystick");
layer.Start(null, InterfaceScaleType.UI, controlsOnly: true);
layer.Submit([Vertex(0, 0), Vertex(120, 0), Vertex(0, 80), Vertex(120, 80)], Matrix.Identity, new Rectangle(0, 0, 120, 80));
Check(!layer.HasPanel, "A full-screen effect does not become a panel");
layer.Skip();
Check(!layer.HitSprite(new Vector2(30, 30)), "Native panel hit testing supersedes sprite measurement");

// Filtering and navigation operate on a snapshot, never on the live control.
ControlLayerPicker.WindowRow[] entries = [
    new(craft, LocaleFixtures.Get("CraftWindow"), LocaleFixtures.Get("MagicStorage"), true),
    new(store, LocaleFixtures.Get("StorageWindow"), LocaleFixtures.Get("MagicStorage"), true),
    new(raw, "Custom panel", LocaleFixtures.Get("Standalone"), false),
    .. Enumerable.Range(0, 12).Select(i => new ControlLayerPicker.WindowRow(
        new($"Other{i:D2}", $"Overlay {i}"), "Overlay", $"Example {i:D2}", false)),
    .. Enumerable.Range(0, 13).Select(i => new ControlLayerPicker.WindowRow(
        new("Paged", $"Layer {i:D2}"), $"Page {i:D2}", "ZZZ", false))
];
var savedTarget = entries[^1].Target;
var owner = new MobileCustomControl { ModUiLayer = new(true, savedTarget), Name = "Jump" };
var picker = new ControlLayerPicker(entries, owner.ModUiLayer);
Check(picker.Filter == "Paged" && picker.WindowPage == 2 &&
    picker.Mods.Skip(picker.ModPage * ControlLayerPicker.Rows).Take(ControlLayerPicker.Rows).Any(m => m.Id == "Paged"),
    "Reopening locates the saved mod and window on both pages");
picker.TurnPage(true, -10);
Check(picker.ModPage == 0 && picker.WindowPage == 2, "Columns page independently");
picker.TurnPage(false, 20);
Check(picker.WindowPage == 2, "Last window page is bounded");
picker.Search("  MAGICstorage ");
Check(picker.Mods.Length == 1 && picker.Mods[0].Count == 2 && picker.Filter == null && picker.WindowPage == 0,
    "Searching internal IDs clears the prior filter and page");
picker.Search(LocaleFixtures.Get("Magic"));
Check(picker.Windows.Length == 2, "Localised mod names can be searched");
picker.Search(LocaleFixtures.Get("Craft"));
Check(picker.Windows.Single().Target == craft, "Localised window names can be searched");
picker.Search("craftingUISTATE");
Check(picker.Windows.Single().Target == craft, "Window class names can be searched");
picker.Search("storageaccess");
Check(picker.Windows.Length == 2, "Internal layer keys can be searched");
picker.Search("NoLayoutAdapter");
Check(picker.Windows.Single().Target == raw, "Sprite-only layers remain selectable without an adapter");
picker.SelectWindow(raw);
Check(picker.Draft == new ModUiLayerPreference(true, raw), "Changing the target keeps its direction");
picker.Search("no such result");
Check(picker.MatchCount == 0 && picker.Pages(true) == 1 && picker.Pages(false) == 1 &&
    picker.Draft.Target == raw, "Empty search retains the draft without invalid pages");
picker.Search("");
Check(picker.MatchCount == entries.Length && picker.Windows[0].Observed && picker.Windows[1].Observed,
    "Clearing search restores the complete list, observed windows first");
picker.SelectMod("MagicStorage");
Check(picker.Windows.Length == 2 && picker.Mods.Length == 15, "Selecting a mod narrows only the windows column");
picker.Choose(null);
Check(owner.ModUiLayer == new ModUiLayerPreference(true, savedTarget) && owner.Name == "Jump",
    "Dismissing the picker discards all edits and preserves the button name");
picker = new ControlLayerPicker([], null);
picker.SelectWindow(craft);
Check(picker.Draft == new ModUiLayerPreference(false, craft), "Selecting the window itself initially puts the control below it");
picker.Choose(new(false));
interfaceEditor.Open(new MobileInterfaceLayoutProfile(), sourceControls);
Check(interfaceEditor.SetControlLayer("interface-control", picker.Draft) && !interfaceEditor.SetControlLayer("interface-control", picker.Draft)
    && interfaceEditor.Control("interface-control").ModUiLayer == new ModUiLayerPreference(false),
    "Global choices work without any windows and applying twice does not duplicate history");
picker.Choose(null);
Check(interfaceEditor.SetControlLayer("interface-control", picker.Draft)
    && interfaceEditor.Control("interface-control").ModUiLayer == null, "Default clears the custom override");
interfaceEditor.Close();

foreach (var (width, height, split) in new[] { (2400, 1080, true), (1280, 720, true), (854, 480, true),
    (640, 360, true), (1024, 768, false), (540, 960, false), (360, 640, false) })
{
    var box = new ControlLayerPickerLayout(width, height, .9f);
    var screen = new Rectangle(0, 0, width, height);
    var mods = box.List(true);
    var windows = box.List(false);
    Check(box.Split == split && screen.Contains(box.Panel) && box.Panel.Contains(mods) && box.Panel.Contains(windows),
        $"On-screen picker at {width}x{height}");
    Check(split ? !mods.Intersects(windows) : mods == windows, $"Correct list mode at {width}x{height}");
    Check(windows.Bottom <= box.At(14, 431, 84, 42).Top && box.Panel.Contains(box.At(box.Width - 144, 488, 130, 46)),
        $"Pager and Apply fit below the list at {width}x{height}");
}
void CheckRows(MobileCustomControl control, MobileControlAction? device, bool modName, int inventoryY, int bindingHeight)
{
    var rows = new ControlPropertyLayout(control, device, modName);
    Check(rows.InventoryY == inventoryY &&
        rows.BindingY >= rows.InventoryY + 48 && rows.DeleteY >= rows.BindingY + bindingHeight &&
        ControlPropertyLayout.Header + rows.DeleteY + 42 <= rows.Height - 56,
        $"Property rows fit for {control.Kind}, {device}, name={modName}");
}
var button = new MobileCustomControl { Kind = MobileCustomControlKind.Button };
CheckRows(button, null, false, 58, 42);
CheckRows(button, null, true, 154, 42);
CheckRows(button, MobileControlAction.MousePanel, false, 250, 42);
CheckRows(button, MobileControlAction.KeyboardPanel, false, 202, 42);
CheckRows(new() { Kind = MobileCustomControlKind.Joystick }, null, false, 58, 42);
CheckRows(new() { Kind = MobileCustomControlKind.RadialMenu }, null, false, 106, 168);
CheckRows(new() { Kind = MobileCustomControlKind.Touchpad, Launcher = new() { Data = new JObject { ["type"] = "touchpad" } } },
    null, false, 58, 0);
var bounds = new Rectangle(8, 8, 1424, 704);
var toolbar = new Rectangle(350, 12, 740, 240);
foreach (var ctrl in new[] { new Rectangle(98, 48, 168, 168), new Rectangle(1170, 110, 150, 150) })
{
    var panel = ControlPropertyLayout.Place(bounds, ctrl, toolbar, 440, 370);
    Check(bounds.Contains(panel) && !panel.Intersects(ctrl) && !panel.Intersects(toolbar),
        "The auto-positioned property panel avoids the selected control and toolbar");
}
var tiny = new Rectangle(4, 4, 352, 632);
Check(tiny.Contains(ControlPropertyLayout.Place(tiny, new(95, 275, 180, 180), new(4, 4, 350, 180), 352, 448)),
    "The property panel stays within the screen even when overlap is unavoidable");

void CheckToolbar(MobileControlLayout layout, int width, int height)
{
    var overlay = MobileToolbarLayout.AddMapOpacityButtons(layout, width, height);
    var actions = new[] { MobileControlAction.PerformanceDisplay, MobileControlAction.Chat, MobileControlAction.MapStyle,
        MobileControlAction.Map, MobileControlAction.MapAlphaDown, MobileControlAction.MapAlphaUp };
    var keys = actions.Select(action => overlay.Buttons.Single(b => b.Action == action)).ToArray();
    var faces = keys.Select(MobileControlGeometry.Bounds).ToArray();
    var screen = new Rectangle(0, 0, width, height);
    for (int i = 0; i < keys.Length; i++) {
        var face = faces[i];
        Check(screen.Contains(face) && keys[i].Contains(keys[i].Center)
            && keys.Count(b => b.Contains(keys[i].Center)) == 1 && !faces.Take(i).Any(other => other.Intersects(face)),
            $"Independent toolbar target for {actions[i]} at {width}x{height}");
        var first = faces[0];
        Check(face == new Rectangle(first.X + (i % 4) * first.Width, first.Y + (i / 4) * first.Height, first.Width, first.Height),
            $"Joined toolbar grid for {actions[i]} at {width}x{height}");
    }
    Check(!layout.Buttons.Any(b => b.Action is MobileControlAction.MapAlphaDown or MobileControlAction.MapAlphaUp)
        && MobileToolbarLayout.AddMapOpacityButtons(overlay, width, height).Buttons.Length == overlay.Buttons.Length,
        "Opacity controls are transient and unique");
}

void CheckSavedToolbar()
{
    var legacy = JsonConvert.DeserializeObject<MobileCustomPreset>("""
        {"Controls":[
          {"Id":"button-Chat","Kind":1,"Action":16,"X":0.9039062,"Y":0.048611112,"Size":0.8205958},
          {"Id":"button-MapStyle","Kind":1,"Action":14,"X":0.93880206,"Y":0.048611112,"Size":0.8205958},
          {"Id":"button-Map","Kind":1,"Action":13,"X":0.9736979,"Y":0.048611112,"Size":0.8205958}
        ]}
        """);
    var config = new MobileJoystickConfig { ControlLayout = MobileControlLayoutMode.Custom, CustomPresets = new() { legacy } };
    var before = JsonConvert.SerializeObject(legacy);
    var fresh = MobileCustomControls.CreateDefaults(config)[0];
    Check(fresh.UseMobileLayoutPositions, "Factory slots stay responsive until edited");
    var wanted = typeof(Game).GetField("_uiScaleWanted", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
    float previous = Game.UIScaleWanted;
    try {
        wanted.SetValue(null, .74f);
        var snapshot = MobileCustomControls.Snapshot(config.ForDefaultLayout(), 2400, 1080);
        var saved = JsonConvert.DeserializeObject<MobileCustomPreset>(JsonConvert.SerializeObject(snapshot));
        var restored = new MobileJoystickConfig { ControlLayout = MobileControlLayoutMode.Advanced, EditedAdvanced = saved };
        var automatic = new MobileJoystickConfig { ControlLayout = MobileControlLayoutMode.Custom, CustomPresets = new() { fresh } };
        var pe = config.ForDefaultLayout();
        var largest = new MobileJoystickConfig { ControlScale = 2.5f };
        foreach (var (width, height) in new[] { (2400, 1080), (1920, 1080), (1024, 768), (854, 384) }) {
            var initial = new Dictionary<int, Rectangle[]>();
            foreach (int percent in Enumerable.Range(50, 51).Concat(Enumerable.Range(50, 51).Reverse())) {
                wanted.SetValue(null, percent / 100f);
                var reference = MobileJoystickLayout.CreateControlsLayout(pe, width, height);
                TouchpadChecks.CheckLayout(reference, pe, width, height, Check);
                TouchpadChecks.CheckLayout(MobileJoystickLayout.CreateControlsLayout(largest, width, height), largest, width, height, Check);
                var bar = MobileJoystickLayout.CreateHotbarLayout(pe, width, height);
                var bag = new MobileInventoryLayout(width, height, 18);
                var targets = reference.Buttons.Where(MobileJoystickLayout.IsToolbarButton).Select(MobileControlGeometry.Bounds).ToArray();
                Check(targets.Length == 4 && targets[0] == MobileJoystickLayout.GetToolbarButton(pe, -1, width, height)
                    && Enumerable.Range(0, 10).All(i => bar.GetSlot(i) == bag.Inventory(i).Bounds), $"PE grid at {percent}%");
                if (initial.TryGetValue(percent, out var first)) Check(targets.SequenceEqual(first), "Scaling back restores every slot");
                else initial.Add(percent, targets);
                foreach (var variant in new[] { config, automatic, restored }) {
                    var current = MobileJoystickLayout.CreateControlsLayout(variant, width, height);
                    CheckToolbar(current, width, height);
                    Check(current.Buttons.Where(MobileJoystickLayout.IsToolbarButton).Select(MobileControlGeometry.Bounds)
                        .OrderBy(b => b.Left).SequenceEqual(targets), $"Saved row follows live scale at {percent}% on {width}x{height}");
                }
            }
        }
    } finally { wanted.SetValue(null, previous); }
    foreach (var (w, h) in new[] { (2400, 1080), (1920, 1080), (1024, 768), (854, 384) }) {
        CheckToolbar(MobileJoystickLayout.CreateControlsLayout(config, w, h), w, h);
        CheckToolbar(MobileJoystickLayout.CreateControlsLayout(config, w, h, fresh), w, h);
    }
    Check(JsonConvert.SerializeObject(legacy) == before, "Reflow does not mutate saved controls");
    legacy.Controls[0].X = .8f;
    var manual = MobileJoystickLayout.CreateControlsLayout(config, 2400, 1080, legacy);
    var chat = manual.Buttons.Single(b => b.Action == MobileControlAction.Chat);
    var performance = manual.Buttons.Single(b => b.Action == MobileControlAction.PerformanceDisplay);
    Check(chat.Center.X == 1920 && performance.Bounds.Right == chat.Bounds.Left && performance.Bounds.Top == chat.Bounds.Top,
        "A missing performance key follows the actual edited row");
    legacy.Controls.Add(new() { Id = "button-PerformanceDisplay", Kind = MobileCustomControlKind.Button,
        Action = MobileControlAction.PerformanceDisplay, X = .3f, Y = .4f, Size = 1 });
    legacy.Controls.Add(new() { Id = "editor", Kind = MobileCustomControlKind.Button,
        Action = MobileControlAction.EditCurrentPage, X = .6f, Y = .06f, Size = 1 });
    var edited = MobileToolbarLayout.AddMapOpacityButtons(MobileJoystickLayout.CreateControlsLayout(config, 2400, 1080, legacy), 2400, 1080);
    Check(edited.Buttons.Single(b => b.Action == MobileControlAction.PerformanceDisplay).Center == new Vector2(720, 432)
        && edited.Buttons.Single(b => b.Action == MobileControlAction.MapAlphaDown).Center.X == chat.Center.X,
        "Keep a manually moved performance key and exclude the editor from the opacity row");
}

void CheckGrappleArtwork(MobileJoystickConfig config, int width, int height, UiTextureSource theme)
{
    var snapshot = MobileCustomControls.Snapshot(config, width, height);
    var saved = JsonConvert.DeserializeObject<MobileCustomPreset>(JsonConvert.SerializeObject(snapshot));
    var control = saved.Controls.Single(c => c.Action == MobileControlAction.Grapple);
    control.X = .7f;
    control.Size = 1.1f;
    MobileControlButton Reload() => MobileJoystickLayout.CreateControlsLayout(config, width, height, saved)
        .Buttons.Single(b => b.Action == MobileControlAction.Grapple);
    var button = Reload();
    var idle = MobileControlArtwork.GrappleKnob(button, Vector2.Zero);
    Check(button.Id == "button-Grapple" && idle.HasValue,
        $"Saved grapple follows the active artwork under {theme}");

    var drag = new MobileGrappleControl();
    var edge = button.Center + Vector2.UnitX * (.9f * button.Radius);
    Check(idle.Value.Center == button.Center && Math.Abs(idle.Value.Radius - button.Radius * .65f) < .001f
        && button.Contains(edge) && !idle.Value.Contains(edge), "The outer grapple pad remains touchable");
    drag.Begin(button, new(1, edge, TouchPhase.Pressed));
    drag.Update(new(1, button.Center + Vector2.UnitY * button.Radius * 2, TouchPhase.Moved), out _);
    var moving = MobileControlArtwork.GrappleKnob(button, drag.KnobOffset).Value;
    Check(drag.Dragging && moving.Radius == idle.Value.Radius && drag.Button.Center == button.Center
        && Vector2.Distance(moving.Center, button.Center + Vector2.UnitY * button.Radius) < .001f,
        "Dragging moves only the inner grapple knob");
    drag.Update(new(1, moving.Center, TouchPhase.Released), out _);
    Check(MobileControlArtwork.GrappleKnob(Reload(), drag.KnobOffset).Value.Center == button.Center,
        "The grapple knob returns to the edited center after release");

    control.CustomTexture = "user.png";
    Check(!MobileControlArtwork.GrappleKnob(Reload(), Vector2.Zero).HasValue, "Custom grapple image wins");
    control.CustomTexture = null;
    control.TextureName = "Jump";
    Check(!MobileControlArtwork.GrappleKnob(Reload(), Vector2.Zero).HasValue, "Selected grapple sprite wins");
    control.Kind = MobileCustomControlKind.Joystick;
    control.JoystickRole = MobileJoystickRole.Grapple;
    control.TextureName = "AttackAimUse";
    Check(MobileControlArtwork.GrappleKnob(Reload(), Vector2.Zero).HasValue, "Grapple sticks share the default pad");
}

void CheckRalControls()
{
    // D-pad cells: corners hold two directions, the center holds none.
    Check(LauncherControlBindings.DPadMask(new Vector2(.5f, .1f)) == 1, "D-pad up cell");
    Check(LauncherControlBindings.DPadMask(new Vector2(.9f, .1f)) == 3, "D-pad up-right corner");
    Check(LauncherControlBindings.DPadMask(new Vector2(.5f, .5f)) == 0, "D-pad center is neutral");
    Check(LauncherControlBindings.DPadMask(new Vector2(.1f, .9f)) == 12, "D-pad down-left corner");
    Check(LauncherControlBindings.DPadMask(new Vector2(2, -1)) == 3, "D-pad clamps outside the grid");

    float accumulated = 0;
    Check(LauncherControlBindings.WheelSteps(ref accumulated, 30, 40, 1) == 0 && accumulated == 30,
        "Wheel travel accumulates below the threshold");
    Check(LauncherControlBindings.WheelSteps(ref accumulated, 50, 40, 1) == 2 && accumulated == 0,
        "Wheel emits whole notches past the threshold");
    Check(LauncherControlBindings.WheelSteps(ref accumulated, -100, 40, 2) == -4 && accumulated == -20,
        "Wheel ratio scales notches and keeps the remainder");
    Check(LauncherControlBindings.WheelSteps(ref accumulated, 10, 0, 1) == 0,
        "Wheel rejects a zero sensitivity");

    foreach (string type in new[] { "dpad", "mousewheel", "text" }) {
        var data = MobileLauncherControl.Defaults(type);
        MobileLauncherControl.Validate(data);
        Check(MobileLauncherControl.Kind(type) == Enum.Parse<MobileCustomControlKind>(
            type == "dpad" ? "DPad" : type == "mousewheel" ? "Mousewheel" : "Text"),
            $"Kind mapping for {type}");
    }
    Check(LauncherControlBindings.Supported("SPECIAL_KEYBOARD")
        && LauncherControlBindings.Supported("SPECIAL_TOUCHPAD_RIGHT_BUTTON"),
        "Special bindings are supported");
    Check(!LauncherControlBindings.Supported("XBOX_BUTTON_A"), "Xbox bindings stay unsupported");

    string layout = """
        {"name":"ral","version":3,"controls":[
          {"type":"dpad","name":"pad","x":0.1,"y":0.6,"width":0.2,"height":0.2,"mode":"KEYBOARD",
           "upKeycode":"KEYBOARD_W","rightKeycode":"MOUSE_LEFT"},
          {"type":"mousewheel","name":"wheel","x":0.8,"y":0.4,"width":0.1,"height":0.3,
           "orientation":"HORIZONTAL","scrollSensitivity":25,"scrollRatio":2},
          {"type":"text","name":"label","x":0.4,"y":0.1,"width":0.3,"height":0.08,"displayText":"Boss HP"},
          {"type":"button","name":"a","x":0.1,"y":0.1,"width":0.1,"height":0.1,
           "mode":"GAMEPAD","keycode":"XBOX_BUTTON_A"},
          {"type":"button","name":"jump","x":0.8,"y":0.8,"width":0.1,"height":0.1,"mode":"KEYBOARD",
           "keycode":"SPECIAL_KEYBOARD","useTextureAlphaHitTest":true,
           "texture":{"normal":{"path":"jump.png","enabled":true},
                      "pressed":{"path":"jump-pressed.png","enabled":true},
                      "toggled":{"path":"jump-toggled.png","enabled":true}}}
        ]}
        """;
    var png = new byte[40];
    System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(0), 0x89504e47);
    System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(4), 0x0d0a1a0a);
    System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(8), 13);
    System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(12), 0x49484452);
    System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(16), 8);
    System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(20), 8);
    var assets = new List<string>();
    var pack = LauncherControlPack.Parse(System.Text.Encoding.UTF8.GetBytes(layout), null,
        name => { assets.Add(name); return png; });
    var kinds = pack.Preset.Controls.Select(control => control.Kind).ToArray();
    Check(kinds.SequenceEqual(new[] { MobileCustomControlKind.DPad, MobileCustomControlKind.Mousewheel,
        MobileCustomControlKind.Text, MobileCustomControlKind.Button }),
        "RAL pack keeps dpad, mousewheel and text, skips the gamepad button");
    Check(pack.Warnings.Any(warning => warning.Contains("GAMEPAD")), "Skipped gamepad control warns");
    var jump = pack.Preset.Controls[^1];
    Check(jump.CustomTexture != null && jump.PressedCustomTexture != null && jump.ToggledCustomTexture != null,
        "Button normal, pressed and toggled textures import");
    Check(assets.All(name => name.StartsWith("assets/", StringComparison.Ordinal)),
        "Texture slots resolve under assets/");
    Check(jump.Launcher.Flag("useTextureAlphaHitTest"), "Alpha hit test survives validation");
    Check(pack.Preset.Controls[2].Launcher.String("displayText") == "Boss HP", "Text label survives import");
    MobileCustomControls.Validate(pack.Preset);
    Check(pack.Preset.Controls.Count == 4, "Preset validation keeps the imported kinds");
}

void CheckPackInputParity()
{
    var packs = new Dictionary<string, MobileJoystickConfig>();
    foreach (var id in new[] { MobileJoystickConfig.PcLayoutPackId, MobileJoystickConfig.PeLayoutPackId, MobileJoystickConfig.CalamityLayoutPackId,
        MobileJoystickConfig.FargoLayoutPackId, MobileJoystickConfig.CompactLayoutPackId })
        packs.Add(id, new MobileJoystickConfig { Extra = new Dictionary<string, JToken> { ["LauncherActiveLayoutPack"] = id } });
    Check(packs.Count == 5 && packs.ContainsKey("857e9452-a09c-3329-8978-daaa5a6f9415"), "All built-in themes use stable IDs");
    foreach (var culture in new[] { "en-US", "zh-Hans", "ru-RU", "pt-BR", "es-ES" }) {
        string labels = UiTextureAssets.ReadText($"Localization/{culture}_Mods.MobileJoystick.hjson");
        Check(labels.Contains("CompactLayoutName") && labels.Contains("FargoTextures"), $"Theme labels in {culture}");
    }
    var source = typeof(UiTextureAssets).GetProperty("Source", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
    var original = UiTextureAssets.Source;
    try {
        var baseline = packs[MobileJoystickConfig.PeLayoutPackId];
        var circle = new MobileLauncherControl { Data = new JObject { ["type"] = "button", ["gameArtwork"] = true, ["shape"] = "CIRCLE" } };
        foreach (var (w, h) in new[] { (2400, 1080), (1920, 1080), (854, 384), (1024, 768) }) {
            source.SetValue(null, UiTextureSource.Pe);
            var reference = MobileJoystickLayout.CreateControlsLayout(baseline, w, h);
            var referenceBar = MobileJoystickLayout.CreateHotbarLayout(baseline, w, h);
            var painted = reference.Buttons.Select(CompactControlArtwork.Style).Where(b => b.Appearance != null).ToArray();
            Check(painted.Length == 16 && reference.Sticks.Count == 2, "Compact covers sixteen actions and both sticks");
            foreach (var stick in reference.Sticks) {
                var styled = CompactControlArtwork.Style(stick);
                Check(styled.Appearance.Number("stickKnobSize") == .36f && stick.Appearance == null
                    && styled.Radius == stick.Radius && styled.Center == stick.Center, "Compact keeps stick geometry");
            }
            foreach (var styled in painted) {
                var raw = reference.Buttons.Single(b => b.Action == styled.Action);
                Check(raw.Appearance == null && raw.Bounds == styled.Bounds && styled.Appearance.Number("borderOpacity") == .53f,
                    $"Compact draws {raw.Action} independently of the input layout");
            }
            var user = new MobileControlButton(MobileControlAction.Jump, "Jump", Vector2.Zero, 20, appearance: circle);
            Check(CompactControlArtwork.Style(user).Appearance == circle, "Keep custom paint");
            Check(CompactControlArtwork.Style(new MobileControlButton(MobileControlAction.Jump, "Jump", Vector2.Zero, 20,
                customTexture: "user.png")).Appearance == null, "Keep custom PNGs");
            var targets = reference.Buttons.Select(button => {
                var corner = button.Center + new Vector2(.85f * button.Radius);
                return (button.Action, button.Bounds, corner, hit: button.Contains(corner));
            }).ToArray();
            foreach (var theme in Enum.GetValues<UiTextureSource>()) {
                source.SetValue(null, theme);
                Check(UiTextureAssets.UseOrnateTextures == (theme is UiTextureSource.Calamity or UiTextureSource.Fargo),
                    $"Use decorated control surfaces for {theme}");
                CheckGrappleArtwork(baseline, w, h, theme);
                Check(!circle.Contains(new(9, 9), Vector2.Zero, new(20)), $"Circular controls keep their corners clear under {theme}");
                foreach (var (name, config) in packs) {
                    var actual = MobileJoystickLayout.CreateControlsLayout(config, w, h);
                    var grapple = actual.Buttons.Single(b => b.Action == MobileControlAction.Grapple);
                    bool nativePad = grapple.Appearance is not { GameSurface: false };
                    Check(MobileControlArtwork.GrappleKnob(grapple, Vector2.Zero).HasValue == nativePad,
                        $"Keep the default grapple pad or the authored surface for {name} under {theme}");
                    CheckToolbar(actual, w, h);
                    TouchpadChecks.CheckLayout(actual, config, w, h, Check);
                    Check(actual.JoystickCenter == reference.JoystickCenter && actual.AttackCenter == reference.AttackCenter
                        && actual.AttackRadius == reference.AttackRadius && actual.JoystickRadius == reference.JoystickRadius,
                        $"Stick parity for {name} with {theme} at {w}x{h}");
                    var bar = MobileJoystickLayout.CreateHotbarLayout(config, w, h);
                    Check(bar.InventoryButton == referenceBar.InventoryButton && bar.SettingsButton == referenceBar.SettingsButton
                        && Enumerable.Range(0, MobileHotbarLayout.SlotCount).All(i => bar.GetSlot(i) == referenceBar.GetSlot(i)),
                        $"Hotbar parity for {name} with {theme} at {w}x{h}");
                    foreach (var expected in targets) {
                        var button = actual.Buttons.Single(b => b.Action == expected.Action);
                        Check(button.Bounds == expected.Bounds && button.Contains(button.Center)
                            && button.Contains(expected.corner) == expected.hit, $"{name} {theme} {expected.Action} target at {w}x{h}");
                    }
                }
            }
        }
    } finally { source.SetValue(null, original); }

    var scaled = new MobileJoystickConfig { ControlScale = 2.5f };
    var automatic = MobileJoystickLayout.CreateControlsLayout(scaled, 1024, 768);
    var snapshot = MobileCustomControls.Snapshot(scaled, 1024, 768);
    var editable = MobileJoystickLayout.CreateControlsLayout(scaled, 1024, 768, snapshot);
    Check(Vector2.Distance(automatic.JoystickCenter, editable.JoystickCenter) < .01f
        && Vector2.Distance(automatic.AttackCenter, editable.AttackCenter) < .01f
        && Math.Abs(automatic.JoystickRadius - editable.JoystickRadius) < .01f
        && Math.Abs(automatic.AttackRadius - editable.AttackRadius) < .01f,
        "Editing a fitted automatic layout preserves both sticks at maximum scale");
    foreach (var originalButton in automatic.Buttons.Where(b => !b.PartOfHotbar)) {
        var copy = editable.Buttons.Single(b => b.Action == originalButton.Action);
        Check(Vector2.Distance(copy.Center, originalButton.Center) < .01f && Math.Abs(copy.Radius - originalButton.Radius) < .01f,
            $"Editing a fitted layout preserves {copy.Action}");
    }

    var custom = new MobileCustomPreset { Controls = new() {
        new() { Id = "aim", Kind = MobileCustomControlKind.Joystick, JoystickRole = MobileJoystickRole.Aim, X = .7f, Y = .65f, Size = .9f }
    } };
    var manual = new MobileJoystickConfig { ControlLayout = MobileControlLayoutMode.Custom, CustomPresets = new() { custom } };
    Check(manual.ControlScale == 1.8f, "Free placement retains its original scale when absent");
    manual.ControlScale = 2.3f;
    var free = MobileJoystickLayout.CreateControlsLayout(manual, 2400, 1080);
    Check(Vector2.Distance(free.AttackCenter, new(1680, 702)) < .01f && Math.Abs(free.AttackRadius - 66 * 2.3f * .9f) < .01f,
        "Authored stick centers and sizes override automatic placement");
    var profile = new MobileInterfaceLayoutProfile { InventoryElements = new() {
        ["Container39"] = new() { CenterX = .35f, CenterY = .6f, Scale = .75f }
    } };
    var bag = new MobileInventoryLayout(2400, 1080, 18, profile);
    var hit = bag.ContainerHit(4);
    Check(bag.Container(4).Bounds == hit && Math.Abs(hit.Center.X - 840) <= 1 && Math.Abs(hit.Center.Y - 648) <= 1,
        "A manually placed chest cell retains its position and exact hit area");
}

void CheckMobileLayout()
{
    var pe = JsonConvert.DeserializeObject<MobileJoystickConfig>("""{"LauncherActiveLayoutPack":"227b1d9c-d7c8-3f61-9974-b871c971b2f1","ControlLayout":1}""");
    Check(PeLayoutMetrics.EquipmentFrame("EmptyPet") == new Rectangle(34, 102, 34, 34)
        && PeLayoutMetrics.EquipmentFrame("EmptyLightPet") == new Rectangle(68, 170, 34, 34)
        && PeLayoutMetrics.EquipmentFrame("EmptyAccessory") == new Rectangle(68, 102, 34, 34)
        && PeLayoutMetrics.EquipmentFrame("EmptyMount") == null, "PE placeholders use separate imported frames and keep other glyphs");
    var wanted = typeof(Game).GetField("_uiScaleWanted", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
    float previous = Game.UIScaleWanted;
    try {
        foreach (var (w, h) in new[] { (2400, 1080), (1920, 1080), (854, 384), (1024, 768), (2560, 1080) })
        foreach (int padding in new[] { 18, 96 })
        foreach (float scale in new[] { .5f, .9f, 1f }) {
            wanted.SetValue(null, scale);
            pe.EdgePadding = padding;
            var bag = new MobileInventoryLayout(w, h, padding);
            var bar = MobileJoystickLayout.CreateHotbarLayout(pe, w, h);
            var screen = new Rectangle(0, 0, w, h);
            var toolbar = Enumerable.Range(0, 3).Select(i => MobileJoystickLayout.GetToolbarButton(pe, i, w, h)).ToArray();
            Check(toolbar.All(r => screen.Contains(r)) && toolbar[0].Right == toolbar[1].Left && toolbar[1].Right == toolbar[2].Left,
                "PE toolbar remains joined and inside the viewport");
            var badge = PeLayoutMetrics.VisibilityBadge(bag.Armor(3, 0));
            Check(screen.Contains(badge) && badge.Center.X > bag.Armor(3, 0).Bounds.Center.X && badge.Height <= bag.Armor(3, 0).Bounds.Height / 3,
                "PE visibility indicator stays in the top corner");
            Check(bar.InventoryButton == bag.LeftTab(0).Bounds && bar.SettingsButton == bag.LeftAction(3).Bounds
                && Enumerable.Range(0, 10).All(i => bar.GetSlot(i) == bag.Inventory(i).Bounds), "PE hotbar stays in place when opening inventory");
            Check(bag.CoinAmmo(57).Bounds.Right < bag.Gear(0, 0).Bounds.Left && bag.Gear(7, 0).Bounds == bag.Container(0).Bounds
                && bag.Container(0).Bounds == bag.Recipe(0).Bounds && bag.Container(0).Bounds == bag.ShopSlot(0).Bounds,
                "PE panels fit side by side and use the same right anchor");
            var hits = Enumerable.Range(0, 40).Select(bag.ContainerHit).ToArray();
            var inventoryHits = Enumerable.Range(0, 58).Select(i => i < 50
                ? bag.Pick(bag.Inventory(i), MobileInterfaceRegion.InventoryItems)
                : bag.Pick(bag.CoinAmmo(i), MobileInterfaceRegion.CoinAmmo, i)).ToArray();
            Check(inventoryHits.Select((hit, i) => screen.Contains(hit) && hit.Contains(i < 50 ? bag.Inventory(i).Bounds : bag.CoinAmmo(i).Bounds)
                && !inventoryHits.Take(i).Any(other => other.Intersects(hit))).All(ok => ok),
                "PE bag, coins and ammunition each own their touch border");
            Check(bag.ShopSlot(1).Bounds == bag.Container(1).Bounds && bag.ShopSlot(5).Bounds == bag.Container(5).Bounds,
                "PE shop fills vertically like the chest");
            Check(hits.Select((hit, i) => screen.Contains(hit) && hit.Contains(bag.Container(i).Bounds)
                && !hits.Take(i).Any(other => other.Intersects(hit))).All(ok => ok), "Chest gutters belong to exactly one touch target");
            var tools = new Rectangle[] { bag.LeftAction(1), bag.LeftAction(2), bag.BagDepositAll, bag.LeftAction(6),
                bag.LeftAction(7), bag.LeftAction(8), bag.Trash, bag.SelectedAction, bag.ContainerOption, bag.ContainerSplit,
                bag.CraftAction, bag.ContainerName }.Concat(MobileInventoryLayout.ContainerActions.Select(a => bag.ContainerAction(a).Bounds)).ToArray();
            Check(tools.Select((box, i) => screen.Contains(box) && !tools.Take(i).Any(other => other.Intersects(box))).All(ok => ok),
                $"PE action targets stay separate at {w}x{h}, {scale}, {padding}");
            Check(bag.ContainerAction(MobileInventoryLayout.ChestAction.Loot).Bounds.Right <= bag.ContainerAction(MobileInventoryLayout.ChestAction.Restock).Bounds.Left
                && bag.ContainerAction(MobileInventoryLayout.ChestAction.Restock).Bounds.Right <= bag.ContainerOption.Bounds.Left
                && bag.ContainerOption.Bounds.Right <= bag.ContainerAction(MobileInventoryLayout.ChestAction.Sort).Bounds.Left,
                "PE horizontal chest actions follow the mobile loot, restock, rename and sort order");
            if (w != 2400 || padding != 18 || scale != 1f) continue;
            Check(toolbar[0].Left == 2156 && toolbar[2].Right == 2381 && toolbar[2].Width == 75 && badge.Width == 23,
                "PE toolbar, outer margin and visibility icon match the phone at full scale");
            Check(bar.GetSlot(0).Center == new Point(144, 432) && bag.Inventory(10).Bounds.Center == new Point(1008, 48)
                && bag.Armor(0, 0).Bounds.Center == new Point(2256, 48) && bag.Armor(3, 0).Bounds.Center == new Point(1968, 48)
                && bag.LoadoutButton.Bounds.Center == new Point(1728, 528), "PE reference centers for bag, armor and accessories");
            var controls = MobileJoystickLayout.CreateControlsLayout(pe, w, h);
            Check(controls.Buttons.Single(b => b.Action == MobileControlAction.PerformanceDisplay).Bounds.Right == toolbar[0].Left
                && bag.SplitTrack.Bounds.Center.Y == bar.GetSlot(0).Center.Y, "Performance precedes chat and the split slider aligns with inventory");
            float unit = 96f / 41;
            Check(Vector2.Distance(controls.JoystickCenter, new Vector2(151 * unit, h - 89 * unit)) < .01f
                && Vector2.Distance(controls.AttackCenter, new Vector2(w - 151 * unit, h - 89 * unit)) < .01f
                && Vector2.Distance(controls.Buttons.Single(b => b.Action == MobileControlAction.QuickPotions).Center,
                    new Vector2(233 * unit, h - 153 * unit)) < .01f, "PE advanced control anchors use the mobile coordinate system");
            Check(bag.CoinAmmo(50).Bounds.Location == new Point(1068, 110) && bag.CoinAmmo(54).Bounds.Location == new Point(1164, 110)
                && bag.CoinAmmo(51).Bounds.Y == 201, "Coin and ammunition offsets use the compact grid");
        }
        var scroll = new PeRecipeScroll();
        scroll.Begin(0, 0);
        scroll.Drag(10f / 41, 20, 1);
        Check(!scroll.Dragging, "Horizontal recipe drag must exceed the threshold");
        scroll.Drag(.5f, 20, 2);
        Check(scroll.Dragging && scroll.Position == .5f, "Recipe grid follows the finger");
        scroll.Release();
        scroll.Advance(20, 3);
        float expected = .5f + (.5f - 10f / 41) * 2 * .75f;
        Check(Math.Abs(scroll.Position - expected) < .001f, "Released grid retains damped momentum");
        scroll.Advance(20, 3);
        Check(Math.Abs(scroll.Position - expected) < .001f, "Redrawing the same tick preserves position");
        scroll.Begin(0, 0);
        scroll.Drag(0, 20, 90);
        scroll.Drag(.5f, 20, 91);
        scroll.Drag(.5f, 20, 91);
        scroll.Release();
        scroll.Advance(20, 92);
        Check(Math.Abs(scroll.Position - 1.25f) < .001f, "Holding still before a flick and repeating its last sample preserve velocity");
        scroll.Begin(1, 4);
        scroll.Advance(20, 5);
        Check(scroll.Position == 1, "Touch stops existing inertia");
        scroll.Drag(-2, 20, 6);
        scroll.Release();
        scroll.Advance(20, 66);
        Check(scroll.Position == 0, "Overdrag returns to the first column");
        pe.HotbarStyle = MobileHotbarStyle.Horizontal;
        Check(MobileJoystickLayout.CreateHotbarLayout(pe, 2400, 1080).Rows == 1, "PE respects an explicit horizontal bar");
        pe.HotbarStyle = MobileHotbarStyle.Vertical;
        var draft = new MobileInterfaceLayoutProfile();
        draft.Set(MobileInterfaceRegion.HotbarVertical, new() { CenterX = .35f, CenterY = .45f, Scale = .75f });
        var moved = MobileJoystickLayout.CreateHotbarLayout(pe, 2400, 1080, true, draft);
        Check(Vector2.Distance(moved.Center, new Vector2(840, 486)) < 1, "PE respects an edited bar position");
    } finally { wanted.SetValue(null, previous); }
}

var hud = new MobileJoystickConfig();
Check(hud.HotbarMode.Orientation == MobileHotbarOrientation.Vertical && hud.HotbarMode.Region == MobileInterfaceRegion.Hotbar,
    "Classic packs use their existing hotbar by default");
var hotbarProfile = new MobileInterfaceLayoutProfile();
hotbarProfile.Set(MobileInterfaceRegion.Hotbar, new() { CenterX = .51f, CenterY = .2f, Scale = .7f });
hud.HotbarOrientation = MobileHotbarOrientation.Horizontal;
Check(hud.HotbarMode.Orientation == MobileHotbarOrientation.Horizontal && hud.HotbarMode.Placement(hotbarProfile).CenterX == .51f,
    "Follow layout respects the pack orientation and position");
foreach (var style in new[] { MobileHotbarStyle.Vertical, MobileHotbarStyle.Horizontal }) {
    hud.HotbarStyle = style;
    var mode = hud.HotbarMode;
    Check((mode.Orientation == MobileHotbarOrientation.Vertical) == (style == MobileHotbarStyle.Vertical)
        && mode.Placement(hotbarProfile) == null, $"Independent geometry for {style}");
    hotbarProfile.Set(mode.Region, new() { CenterX = .3f, CenterY = .3f * (int)style, Scale = .8f });
}
var savedBar = JsonConvert.DeserializeObject<MobileJoystickConfig>(JsonConvert.SerializeObject(hud));
Check(savedBar.HotbarStyle == MobileHotbarStyle.Horizontal && savedBar.HotbarOrientation == MobileHotbarOrientation.Horizontal,
    "Saving a hotbar override preserves the pack orientation");
var clonedBar = hotbarProfile.Clone();
clonedBar.Validate();
foreach (var style in Enum.GetValues<MobileHotbarStyle>()) {
    hud.HotbarStyle = style;
    Check(hud.HotbarMode.Placement(clonedBar)?.CenterY == (style == MobileHotbarStyle.FollowLayout ? .2f : .3f * (int)style),
        $"Edits stay separate when switching back to {style}");
}

var assembly = typeof(MobileCustomControl).Assembly;
foreach (var name in assembly.GetManifestResourceNames().Where(n => n.EndsWith(".hjson")))
{
    using var reader = new StreamReader(assembly.GetManifestResourceStream(name));
    var catalog = JObject.Parse(Hjson.HjsonValue.Parse(reader.ReadToEnd()).ToString());
    var ui = catalog["UI"];
    Check(!string.IsNullOrWhiteSpace((string)catalog.SelectToken("Configs.MobileControlAction.AimModeToggle.Tooltip")),
        $"Aim toggle instructions in {name}");
    string[] required = ["VanillaUI", "ModUiLayer", "ModLayerBelow", "ModLayerFilter", "ModLayerSearch", "ModLayerDefaultHint",
        "PanelPriority", "PrioritySmart", "PriorityPanels", "PriorityControls", "PriorityHide", "HideCoveredControls", "RestoreCoveredControls",
        "ModLayerWindows", "ModLayerNoMatches", "ModLayerAllAbove", "ModLayerAllBelow", "Apply", "Cancel", "Close",
        "HealthAndManaStyle", "HotbarOrientation", "HotbarVertical", "HotbarHorizontal", "NativeMinimapBorder", "FollowLayout",
        "IncludeRightClickInAimCycle", "AimByCategory", "AimGlobal", "AimAndUse", "AimOnly", "MouseRightClick"];
    Check(required.All(key => !string.IsNullOrWhiteSpace((string)ui[key])), name);
}
CheckGameplayControls();
CheckPointerOwnership();
TouchpadChecks.Run(Check);

void CheckPointerOwnership()
{
    var owner = new TouchPointerOwner();
    var start = new Vector2(893, 161);
    var end = new Vector2(1000, 320);
    var stick = new MobileTouchContact(1, new Vector2(40, 360), TouchPhase.Pressed);
    var tap = new MobileTouchContact(2, start, TouchPhase.Pressed);
    var move = new MobileTouchContact(2, end, TouchPhase.Moved);
    var up = new MobileTouchContact(2, end, TouchPhase.Released);
    int classifications = 0;
    TouchPointerRoute Route(MobileTouchContact contact)
    {
        classifications++;
        return contact.Id == 1 ? TouchPointerRoute.Control :
            contact.Id == 2 ? TouchPointerRoute.Interface : TouchPointerRoute.Direct;
    }

    Check(owner.Sample([stick], Route) == null, "Movement never generates a mouse down");
    var held = new MobileTouchContact(1, start, TouchPhase.Moved);
    Check(owner.Sample([held, tap], Route) == (start, true) && owner.InterfaceActive,
        "A second finger can press a window while moving");
    Check(owner.Sample([move, held], Route) == (end, true) && owner.OwnsInterface(2),
        "Keep the window through a drag outside its bounds");
    Check(owner.Sample([held, up], Route) == (end, false) && owner.InterfaceActive,
        "Deliver the release at the final point before relinquishing the window");
    Check(owner.Sample([held], Route) == null && !owner.InterfaceActive && classifications == 2,
        "A held stick cannot take over the released mouse");
    owner.Reset();
    var direct = new MobileTouchContact(3, start, TouchPhase.Pressed);
    Check(owner.Sample([direct], Route) == (start, true) && !owner.InterfaceActive,
        "Unregistered widgets get a direct mouse without a panel lookup result");
    owner.ClaimInterface();
    Check(owner.OwnsInterface(3), "An ordinary widget can claim a direct press");
    Check(owner.Sample([new(3, start, TouchPhase.Released)], Route) == (start, false),
        "One native up after a fast tap");
    Check(owner.Sample([], Route) == null && !owner.InterfaceActive, "No synthetic replay after a fast tap");
    owner.Sample([tap], Route);
    Check(owner.Sample([new(2, start, TouchPhase.Invalid)], Route) is { Pressed: false, Position.X: < 0 },
        "Cancellation releases outside the widget");
    owner.Sample([tap], Route);
    Check(owner.Sample([], Route) is { Pressed: false, Position.X: < 0 }, "Missing owner cancels the gesture");
    owner.Sample([tap], Route);
    owner.Reset();
    Check(owner.Sample([move], Route) == null && !owner.InterfaceActive, "Page changes cannot inherit a drag");
    owner.Sample([tap], Route);
    Check(owner.Sample([move, direct], Route) == (end, true), "A second direct press cannot steal a drag");
    owner.Sample([up, new(3, start, TouchPhase.Moved)], Route);
    Check(owner.Sample([new(3, start, TouchPhase.Moved)], Route) == null, "No handoff to a held finger");
}
Console.WriteLine($"PASS: {checks} control layer, preset and localization checks");

void CheckAimModes()
{
    var config = JsonConvert.DeserializeObject<MobileJoystickConfig>("{}");
    config.Apply();
    var toggle = MobileSettingsCatalog.Create(4, null, null, null, null).Single(item => item.LabelKey == "IncludeRightClickInAimCycle");
    Check(toggle.ModSetting && toggle.Kind == MobileSettingKind.Toggle && toggle.Read() == 0,
        "Existing profiles start with two aim modes and expose the optional right click setting");
    MobileJoystickInput.DrawnCursor = new Vector2(150, 120);
    MobileJoystickInput.SyncAimMode(config, MobileAimCategory.Bow);
    Check(MobileJoystickInput.AimAndUseMode, "Start in aim and use");

    void Press(string label, string glyph)
    {
        MobileJoystickInput.CycleAimMode();
        MobileJoystickInput.SyncAimMode(config, MobileAimCategory.Bow);
        Check(MobileJoystickInput.AimAndUseMode == (label == "AimAndUse")
            && MobileJoystickInput.AimOnlyMode == (label == "AimOnly")
            && MobileJoystickInput.AimRightClickMode == (label == "MouseRightClick")
            && MobileJoystickInput.AimStatus && MobileJoystickInput.StatusText == MobileSettingsCatalog.Text(label)
            && MobileControlArtwork.GetActionGlyph(MobileControlAction.AimModeToggle) == glyph,
            $"One press selects {label} with the matching message and icon");
    }

    Press("AimOnly", "PhoneAimCross");
    Press("AimAndUse", "PhoneAimModeGlyph");
    Check(config.AimMode == MobileAimMode.ByCategory, "Fresh profiles remember aim by category");
    MobileJoystickInput.SyncAimMode(config, MobileAimCategory.Bow);
    Press("AimOnly", "PhoneAimCross");
    toggle.Write(1);
    MobileJoystickInput.SyncAimMode(config, MobileAimCategory.Bow);
    Check(MobileJoystickInput.AimOnlyMode, "Adding right click leaves aim only active");
    var saved = JsonConvert.DeserializeObject<MobileJoystickConfig>(JsonConvert.SerializeObject(config));
    Check(saved.IncludeRightClickInAimCycle && saved.AimMode == MobileAimMode.ByCategory, "Persist the opt-in separately from placement");
    Press("MouseRightClick", "PhoneInteractGlyph");
    Press("AimAndUse", "PhoneAimModeGlyph");
    Press("AimOnly", "PhoneAimCross");
    Press("MouseRightClick", "PhoneInteractGlyph");
    MobileJoystickInput.SyncAimMode(config, MobileAimCategory.Pickaxe);
    Check(MobileJoystickInput.AimAndUseMode, "Right click is scoped to the selected category");
    MobileJoystickInput.SyncAimMode(config, MobileAimCategory.Bow);
    Check(MobileJoystickInput.AimRightClickMode, "Switching back restores the optional right click");
    config.AimModes[MobileAimCategory.AutoBow] = AimStickMode.RightClick;
    toggle.Write(0);
    Check(!config.AimModes.ContainsValue(AimStickMode.RightClick), "Opting out also clears inactive right click selections");
    MobileJoystickInput.SyncAimMode(config, MobileAimCategory.Bow);
    Check(MobileJoystickInput.AimAndUseMode && MobileJoystickInput.StatusTextOpacity == 0, "Disabling right click clears the active mode and message");
    Press("AimOnly", "PhoneAimCross");
    Press("AimAndUse", "PhoneAimModeGlyph");
    MobileJoystickInput.SyncAimMode(config, MobileAimCategory.ManualGun);
    Check(MobileJoystickInput.AimOnlyMode && !MobileJoystickInput.SmartCursorEnabled, "Manual guns start with precision aim only");
    MobileJoystickInput.ToggleSmartCursor();
    Check(MobileJoystickInput.AimOnlyMode && MobileJoystickInput.SmartCursorEnabled, "Smart cursor works independently in aim only");
    MobileJoystickInput.SyncAimMode(config, MobileAimCategory.Pickaxe);
    Check(MobileJoystickInput.AimAndUseMode && MobileJoystickInput.SmartCursorEnabled, "Pickaxes use the smart cursor by default");
    MobileJoystickInput.CycleAimMode();
    MobileJoystickInput.ToggleSmartCursor();
    var reloaded = JsonConvert.DeserializeObject<MobileJoystickConfig>(JsonConvert.SerializeObject(config));
    reloaded.Apply();
    MobileJoystickInput.SyncAimMode(reloaded, MobileAimCategory.ManualGun);
    Check(MobileJoystickInput.AimOnlyMode && MobileJoystickInput.SmartCursorEnabled, "Restore the gun cursor after reloading");
    MobileJoystickInput.SyncAimMode(reloaded, MobileAimCategory.Pickaxe);
    Check(MobileJoystickInput.AimOnlyMode && !MobileJoystickInput.SmartCursorEnabled, "Restore both pickaxe choices after reloading");
    MobileJoystickInput.SyncAimMode(reloaded, MobileAimCategory.Bow);
    Check(MobileJoystickInput.AimAndUseMode && !MobileJoystickInput.SmartCursorEnabled, "Bow choices are independent of guns");
    reloaded.AimMode = MobileAimMode.AimAndUse;
    MobileJoystickInput.SyncAimMode(reloaded, MobileAimCategory.ManualGun);
    Check(MobileJoystickInput.AimAndUseMode, "Global mode starts with use enabled");
    MobileJoystickInput.CycleAimMode();
    MobileJoystickInput.SyncAimMode(reloaded, MobileAimCategory.Bow);
    Check(MobileJoystickInput.AimOnlyMode, "Global mode follows the player across item changes");
    reloaded.AimMode = MobileAimMode.ByCategory;
    MobileJoystickInput.SyncAimMode(reloaded, MobileAimCategory.Bow);
    Check(MobileJoystickInput.AimAndUseMode, "Global changes preserve the per-category choice");
    var legacy = JsonConvert.DeserializeObject<MobileJoystickConfig>("""{"AimMode":1,"WeaponSmartCursor":false}""");
    Check(legacy.AimMode == MobileAimMode.AimAndUse && !legacy.WeaponSmartCursor && legacy.AimModes.Count == 0,
        "Old profiles keep their global selection and cursor preference");
    MobileJoystickInput.DrawnCursor = null;
    CheckAimCategories();
}

void CheckAimCategories()
{
    var categories = JsonConvert.DeserializeObject<byte[]>(UiTextureAssets.ReadText("Assets/aim-categories.json"));
    Check(categories.Length == 6196 && categories.All(id => id > 0 && Enum.IsDefined((MobileAimCategory)id)),
        "Each reference item has a valid mobile category");
    var item = (Terraria.Item)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Terraria.Item));
    item.stack = 1;
    item.createTile = item.tileWand = -1;
    void Expect(int id, MobileAimCategory category, bool smart, bool use, float deadZone)
    {
        item.type = id;
        Check(MobileAimCategories.ForItem(item) == category &&
            MobileAimCategories.Defaults(category) == new MobileAimDefaults(smart, use, deadZone),
            $"Item {id} uses {category} defaults");
    }
    Expect(ItemID.CopperPickaxe, MobileAimCategory.Pickaxe, true, true, 0);
    Expect(ItemID.TerraBlade, MobileAimCategory.AutoProjectile, true, true, 0);
    Expect(ItemID.DirtBlock, MobileAimCategory.PlaceMulti, false, false, 0);
    Expect(ItemID.WoodenBow, MobileAimCategory.Bow, false, true, .30f);
    Expect(ItemID.FlintlockPistol, MobileAimCategory.ManualGun, false, false, .30f);
    Expect(ItemID.Minishark, MobileAimCategory.AutomaticGun, false, true, .30f);
    Expect(ItemID.GrapplingHook, MobileAimCategory.Hook, false, true, .425f);
    Expect(ItemID.LastPrism, MobileAimCategory.Magic, false, false, 0);
    item.useAmmo = AmmoID.Arrow;
    Expect(ItemID.Count, MobileAimCategory.Bow, false, true, .30f);
    item.autoReuse = true;
    Expect(ItemID.Count + 1, MobileAimCategory.AutoBow, false, true, .30f);
    item.useAmmo = AmmoID.Bullet;
    Expect(ItemID.Count + 2, MobileAimCategory.AutomaticGun, false, true, .30f);
    item.useAmmo = 0;
    item.createTile = 1;
    Expect(ItemID.Count + 3, MobileAimCategory.PlaceMulti, false, false, 0);

    foreach (var category in Enum.GetValues<MobileAimCategory>())
        Check(!MobileStickMotion.CanFire(Vector2.UnitX, category, AimStickMode.AimOnly), $"Aim only suppresses {category}");
    foreach (int radius in new[] { 80, 200 }) {
        bool Fire(MobileAimCategory category, float fraction) => MobileStickMotion.CanFire(
            MobileStickMotion.TouchAxis(new Vector2(radius * fraction, 0), radius), category, AimStickMode.AimAndUse);
        Check(!Fire(MobileAimCategory.Bow, .299f) && Fire(MobileAimCategory.Bow, .30f), "Bow threshold scales with pad size");
        Check(!Fire(MobileAimCategory.Hook, .424f) && Fire(MobileAimCategory.Hook, .425f), "Hook threshold scales with pad size");
        Check(Fire(MobileAimCategory.Pickaxe, 0) && !Fire(MobileAimCategory.NonFire, 1), "Tools fire at center and equipment never fires");
    }
    var origin = MobileControlViewport.StickCenter(false, 2400, 1080, 2f, 18f, Vector2.Zero);
    Check(origin == new Vector2(2048, 873), "Simple layout keeps its landscape touch origin");
    foreach (var (width, height) in new[] { (1280, 720), (1920, 1080), (2400, 1080), (2048, 1536) }) {
        var profile = new MobileJoystickConfig { ControlScale = 2f, EdgePadding = 18 };
        var layout = MobileJoystickLayout.CreateControlsLayout(profile, width, height);
        Check(layout.AttackRadius == 52f * (layout.Scale * (48f / 41f)), $"Aim travel scales with the viewport at {width}x{height}");
        foreach (var button in layout.Buttons.Where(b => b.Action is MobileControlAction.AimModeToggle or MobileControlAction.SmartCursor
            or MobileControlAction.UseItem or MobileControlAction.Jump or MobileControlAction.Grapple or MobileControlAction.TargetLockToggle)) {
            Check(new Rectangle(0, 0, width, height).Contains(button.Bounds)
                && Vector2.Distance(button.Center, layout.AttackCenter) > layout.AttackRadius + button.Radius,
                $"{button.Action} stays on screen and clear of the aim stick at {width}x{height}");
        }
    }
    foreach (float scale in new[] { .5f, 1f, 1.5f }) {
        float radius = 120f * scale;
        Vector2 inner = new Vector2(51, 1) * scale;
        Vector2 outer = new Vector2(55, 1) * scale;
        Check(MobileStickMotion.PressOffset(inner, radius) == inner && MobileStickMotion.PressOffset(outer, radius) == Vector2.Zero,
            "Only the inner press starts a relative drag");
        Check(MobileJoystickInput.StickOffset(new Vector2(100 * scale, 0), radius).X is > .833f and < .834f
            && Vector2.Distance(MobileJoystickInput.StickOffset(new Vector2(212 * scale, 0), radius), Vector2.UnitX) < .000001f,
            "The aim knob follows the drag up to the rim");
    }
    Check(MobileStickMotion.DragDelta(new Vector2(-.5f, .49f)) == Vector2.Zero
        && MobileStickMotion.DragDelta(Vector2.UnitX) == Vector2.UnitX, "Ignore rounding noise at the press origin but retain a one pixel drag");
    Check(MobileStickRange.ThrowRadius(5, 4, 10, false) == new Vector2(256, 224)
        && MobileStickRange.ThrowRadius(18, 16, 10, true) == new Vector2(464, 400)
        && MobileStickRange.ThrowRadius(6, 5, 0, false) == new Vector2(112, 80),
        "Mobile aim compensates the vertical base in ordinary and extended reach while retaining bonuses");
    var diagonal = MobileStickMotion.TouchAxis(new Vector2(25.5f, 34f), 100f);
    Check(diagonal == new Vector2(.255f, .340f)
        && !MobileStickMotion.CanFire(diagonal, MobileAimCategory.Hook, AimStickMode.AimAndUse)
        && MobileStickMotion.CanFire(MobileStickMotion.TouchAxis(new Vector2(25.6f, 34f), 100f),
            MobileAimCategory.Hook, AimStickMode.AimAndUse), "Preserve the mobile hook threshold on a diagonal");
    float opacity = 0f;
    for (int tick = 1; tick <= 20; tick++) opacity = MobileStickMotion.Fade(opacity, true);
    Check(opacity == 1f && MobileStickMotion.Fade(opacity, true) == 1f, "Smart cursor reaches full opacity in twenty ticks");
    for (int tick = 1; tick <= 19; tick++) opacity = MobileStickMotion.Fade(opacity, false);
    Check(Math.Abs(opacity - .05f) < .00001f && MobileStickMotion.Fade(opacity, false) == 0f,
        "Smart cursor fades away on release even when aim only parks the pointer");
    Check(MobileStickMotion.Recenter(new(100, -100), false) == new Vector2(81, -81)
        && MobileStickMotion.Recenter(new(100, -100), true) == new Vector2(95, -95)
        && MobileStickMotion.Recenter(new(1, -1), true) == Vector2.Zero, "Smart aim returns at the mobile rates without drifting");
}

void CheckGameplayControls()
{
    // Exercise gameplay controls without starting the graphics client or loading a save.
    Terraria.Program.SavePath = AppContext.BaseDirectory;
    Game.gameMenu = false;
    Game.hasFocus = Game.playerInventory = true;
    Game.myPlayer = 0;
    var player = Game.player[0] = (Terraria.Player)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Terraria.Player));
    player.tileEntityAnchor.Clear();
    using var session = new MobileControlsSession();
    const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.NonPublic;
    typeof(MobileControlsSession).GetField("current", hidden | System.Reflection.BindingFlags.Static).SetValue(null, session);
    var systems = (Dictionary<Type, MobileSystem>)typeof(MobileControlsSession)
        .GetField("instances", hidden | System.Reflection.BindingFlags.Instance).GetValue(session);
    systems.Add(typeof(MobileMenuSystem), new MobileMenuSystem());
    systems.Add(typeof(MobileInventorySystem), new MobileInventorySystem());
    systems.Add(typeof(MobileMinimapSystem), new MobileMinimapSystem());
    CheckAimModes();
    CheckMobileLayout();
    CheckSavedToolbar();
    TouchpadChecks.CheckPreset(Check);
    CheckPackInputParity();
    CheckRalControls();
    LayoutParityChecks.Run(Check);
    var config = new MobileJoystickConfig();
    config.Apply();

    var toggle = new MobileControlButton(MobileControlAction.ToggleGameControls, "Settings", default, 24, "toggle", showInInventory: true);
    var jump = new MobileControlButton(MobileControlAction.Jump, "Jump", default, 24, showInInventory: true);
    var pad = new MobileLauncherControl { Data = MobileLauncherControl.Defaults("touchpad") };
    var visiblePad = new MobileControlButton(MobileControlAction.LauncherControl, "", default, 24, "pad", launcher: pad);
    var padToggle = new MobileControlButton(MobileControlAction.ToggleTouchpad, "", default, 24, "switch");
    var hiddenPad = new MobileControlButton(MobileControlAction.LauncherControl, "", default, 24, "hidden-pad",
        launcher: pad, showInInventory: false);
    Check(MobileJoystickInput.InventoryVisibilitySetting(new() { Kind = MobileCustomControlKind.Touchpad, Launcher = pad }),
        "The editor mirrors default pad visibility");
    var fallback = new MobileControlButton(MobileControlAction.ToggleGameControls, "Settings", default, 24);
    var radial = new MobileControlButton(MobileControlAction.RadialMenu, "Wheel", default, 24,
        radialActions: [MobileControlAction.ToggleGameControls], showInInventory: false);
    var imported = new MobileControlButton(MobileControlAction.LauncherControl, "", default, 24,
        launcher: new() { Data = new JObject { ["keycode"] = "ACTION_ToggleGameControls" } });
    void Expect(MobileControlButton control, bool available, string reason)
    {
        Check(MobileJoystickInput.ShowOnInventoryOverlay(control) == available &&
            MobileJoystickInput.IsButtonAvailable(control) == available, reason);
    }

    foreach (bool shop in new[] { false, true })
    {
        typeof(Terraria.Player).GetProperty("talkNPC").SetValue(player, shop ? 6 : -1);
        typeof(Game).GetProperty("npcShop").SetValue(null, shop ? 1 : 0);
        Check(MobileJoystickInput.InventoryGameplayControls == !shop && MobileJoystickInput.ShowNpcControls == shop,
            "Select the inventory or NPC shop route");
        Expect(toggle, true, "The visible toggle can hide controls");
        Expect(visiblePad, true, "A touchpad remains available over the inventory and shops");
        Expect(padToggle, true, "The touchpad button stays visible on panels");
        MobileJoystickInput.ToggleTouchpad();
        Expect(visiblePad, false, "A hidden pad cannot intercept panel input");
        Expect(padToggle, true, "The button can restore the touchpad");
        Expect(jump, true, "Hiding the pad does not hide other controls");
        MobileJoystickInput.ToggleTouchpad();
        Expect(visiblePad, true, "Restore the pad without closing the panel");
        Expect(hiddenPad, false, "An explicit inventory opt-out wins over the touchpad default");
        config.HideGameControls = true;
        Expect(visiblePad, false, "Hidden controls cannot capture pad gestures");
        Expect(padToggle, false, "The pad switch follows global control visibility");
        Expect(toggle, true, "The same toggle can restore hidden controls");
        Expect(fallback, true, "A layout without a toggle can use the generated restore button");
        Expect(radial, true, "A radial toggle remains accessible while hidden");
        Expect(imported, true, "An imported toggle remains accessible while hidden");
        Expect(jump, false, "Ordinary controls stay hidden");
        config.HideGameControls = false;
        Expect(jump, true, "Restore ordinary inventory controls");
        Expect(radial, false, "Restore the saved panel visibility after showing controls");
    }
    TouchpadChecks.CheckHud(config, Check);
}
