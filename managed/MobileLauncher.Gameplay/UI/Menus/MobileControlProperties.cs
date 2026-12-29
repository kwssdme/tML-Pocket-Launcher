using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Newtonsoft.Json.Linq;
using Terraria;
using Terraria.GameContent;

namespace MobileJoystick;

public partial class MobileMenuSystem
{
    private static readonly string[] CornerSides = { "ALL", "LEFT", "RIGHT", "TOP", "BOTTOM" };
    private int propertyPage, propertyVertex, modIconPage;
    private Terraria.ModLoader.ModItem[] modIconChoices;
    private Task<string> propertyTextureRequest;
    private MobileCustomControl propertyTextureOwner;
    private Vector2 detailPosition;
    private enum PropertyDrag { None, Pressed, Slider, Moving }
    private PropertyDrag propertyDrag;
    private Rectangle propertyStartPanel;
    private Vector2 propertyStart;
    private string propertySlider;
    private bool propertyValueChanged;
    private Vector2 PropertyPointer => released ? clickReleasePosition : pointer;

    private bool PropertySliderHeld(string key, Rectangle track, Rectangle knob)
    {
        if (pressed && propertyDrag == PropertyDrag.Pressed && (track.Contains(propertyStart.ToPoint()) || knob.Contains(propertyStart.ToPoint()))) {
            propertyDrag = PropertyDrag.Slider;
            propertySlider = key;
        }
        return propertyDrag == PropertyDrag.Slider && propertySlider == key;
    }

    private void MovePropertyPanel(bool details, int width, int height)
    {
        propertyDrag = PropertyDrag.Moving;
        int gap = PropertyEdgeGap();
        Vector2 delta = PropertyPointer - propertyStart;
        var position = new Vector2(
            Math.Clamp((propertyStartPanel.X + delta.X - gap) / Math.Max(1, width - propertyStartPanel.Width - 2 * gap), 0f, 1f),
            Math.Clamp((propertyStartPanel.Y + delta.Y - gap) / Math.Max(1, height - propertyStartPanel.Height - 2 * gap), 0f, 1f));
        if (details) detailPosition = position;
        else propertyPosition = position;
        consumed = true;
    }

    private Rectangle DetailBounds(int width, int height, out float scale)
    {
        int gap = PropertyEdgeGap();
        scale = Math.Min(layout.Scale, Math.Min((width - 2 * gap) * .43f / 560, (height - 2 * gap) * .78f / 390));
        int w = Math.Max(1, (int)(560 * scale)), h = Math.Max(1, (int)(390 * scale));
        return new Rectangle(gap + (int)(detailPosition.X * (width - 2 * gap - w)),
            gap + (int)(detailPosition.Y * (height - 2 * gap - h)), w, h);
    }

    private void FinishPropertyDrag()
    {
        if (propertyValueChanged) RecordCustomEdit();
        propertyValueChanged = false;
        propertyDrag = PropertyDrag.None;
        propertySlider = null;
    }

    // Keep native bindings and center coordinates until an option actually needs a launcher control.
    private static MobileLauncherControl ControlStyle(MobileCustomControl c)
    {
        if (c.Launcher != null) return c.Launcher;
        if (c.Appearance == null) {
            string type = MobileLauncherControl.TypeName(c.Kind);
            c.Appearance = new() { Data = MobileLauncherControl.Defaults(type) };
            var data = c.Appearance.Data;
            data["gameArtwork"] = true;
            data["shape"] = "CIRCLE";
            data["bgColor"] = -1;
            data["opacity"] = data["textOpacity"] = data["stickOpacity"] = 1f;
            data["stickKnobSize"] = .5f;
        }
        return c.Appearance;
    }

    private static string PropertyKey(MobileControlAction action, string key) => action switch {
        MobileControlAction.ModKeybind => "TRIGGER_" + key,
        MobileControlAction.KeyboardKey => MobileKeyboardBindings.LauncherPrefix + key,
        MobileControlAction.Unbound => "UNKNOWN", _ => "ACTION_" + action
    };

    private static Vector2 EditorDimensions(MobileCustomControl control, int width, int height) =>
        MobileJoystickLayout.GetCustomControlDimensions(control, MobileJoystickConfig.Instance, width, height);

    private void ConstrainCustomControl(MobileCustomControl control, int width, int height)
    {
        var center = MobileJoystickLayout.GetCustomControlCenter(control, width, height, EditorDimensions(control, width, height));
        MobileJoystickLayout.SetCustomControlCenter(MobileJoystickConfig.Instance, editorDraft, control, width, height, center);
    }

    private static float EditorDimensionUnit(MobileCustomControl control, int width, int height) =>
        MobileJoystickLayout.LauncherDimensionUnit(control, MobileJoystickConfig.Instance, width, height);

    private static MobileLauncherControl EditableLauncher(MobileCustomControl c, int width, int height)
    {
        if (c.Launcher != null) return c.Launcher;
        var style = ControlStyle(c).Clone();
        var size = EditorDimensions(c, width, height);
        var center = MobileJoystickLayout.GetCustomControlCenter(c, width, height, size);
        float unit = EditorDimensionUnit(c, width, height);
        style.Data["width"] = size.X / unit;
        style.Data["height"] = size.Y / unit;
        style.Data["name"] = c.Name ?? "";
        if (c.Kind == MobileCustomControlKind.Button) {
            var binding = EditorBinding(c, -1);
            style.Data["keycode"] = PropertyKey(binding.Action, binding.Key);
            style.Data["nativeButton"] = c.Action is not (MobileControlAction.ModKeybind or MobileControlAction.KeyboardKey or MobileControlAction.Unbound);
        } else if (c.Kind == MobileCustomControlKind.RadialMenu) {
            style.Data["sectorCount"] = 4;
            style.Data["sectors"] = new JArray(Enumerable.Range(0, 4).Select(i => {
                var binding = EditorBinding(c, i);
                return new JObject { ["keycode"] = PropertyKey(binding.Action, binding.Key), ["label"] = "" };
            }));
        }
        c.X = (center.X - size.X * .5f) / width;
        c.Y = (center.Y - size.Y * .5f) / height;
        c.Launcher = style;
        return style;
    }

    private void DrawMoreProperties(SpriteBatch sb, MobileCustomControl c, int width, int height, Rectangle panel)
    {
        if (propertyTextureRequest is { IsCompleted: true } result) {
            propertyTextureRequest = null;
            try {
                if (result.GetAwaiter().GetResult() is string png && editorDraft.Controls.Contains(propertyTextureOwner)) {
                    if (!CustomControlTextures.CanLoad(png)) throw new FormatException();
                    propertyTextureOwner.CustomTexture = png;
                    if (propertyTextureOwner.Launcher != null) propertyTextureOwner.Launcher.Data["paintOverTexture"] = false;
                    RecordCustomEdit();
                }
            } catch (Exception error) {
                MobileControlsSession.Logger.Warn("Could not load control PNG", error);
                Main.NewText(T("PropertyPngError"), Color.OrangeRed);
            } finally { propertyTextureOwner = null; }
        }
        var style = c.Launcher ?? c.Appearance;
        string shape = style?.String("shape", "CIRCLE") ?? "CIRCLE";
        bool button = c.Kind == MobileCustomControlKind.Button, stick = c.Kind == MobileCustomControlKind.Joystick;
        bool wheel = c.Kind == MobileCustomControlKind.RadialMenu;
        bool image = !string.IsNullOrEmpty(c.CustomTexture) && style?.Flag("paintOverTexture") != true;
        bool gameSurface = style?.GameSurface ?? true;
        bool border = !image && !gameSurface;
        var titleBinding = EditorBinding(c, -1);
        bool text = LauncherControlArtwork.HasPropertyLabel(c, titleBinding.Action, image);
        Span<int> available = stackalloc int[9];
        int pages = 0;
        if (!stick || !image) available[pages++] = 1;
        available[pages++] = 2;
        available[pages++] = 3;
        available[pages++] = 4;
        if (border) available[pages++] = 5;
        if (text) available[pages++] = 6;
        if (stick || wheel && c.Launcher != null) available[pages++] = 7;
        if (button && !image && shape == "POLYGON") available[pages++] = 8;
        propertyPage = Math.Clamp(propertyPage, 0, pages - 1);
        DrawEditorPanel(sb, panel);
        Rectangle At(float x, float y, float w, float h) => PropertyAt(panel, x, y, w, h);
        string title = !string.IsNullOrWhiteSpace(c.Name) ? c.Name : c.Kind == MobileCustomControlKind.Button
            ? CustomBindingLabel(titleBinding.Action, titleBinding.Key, titleBinding.Key, c.AdditionalModKeybinds) : T(c.Kind.ToString());
        Label(sb, title, At(12, 8, 536, 46), .76f, true, display: true);

        int row = 0;
        Rectangle Row() => At(12, 58 + row++ * 54, 536, 46);
        bool Button(Rectangle rect, string text) {
            DrawEditorSurface(sb, rect, EditorPressed(rect));
            Label(sb, text, rect, .70f, true);
            return Hit(rect);
        }
        void Changed() { ConstrainCustomControl(c, width, height); RecordCustomEdit(); }
        void Choice(string key, string value, Action change) {
            if (!Button(Row(), T(key) + "   " + value)) return;
            change();
            Changed();
        }
        void Bar(string key, float value, float min, float max, Action<float> change, string suffix = "") {
            Rectangle r = Row();
            DrawEditorSurface(sb, r);
            var label = r; label.Width = r.Width * 4 / 10;
            Label(sb, T(key), label, .65f, true);
            var hit = new Rectangle(label.Right, r.Y, r.Width * 4 / 10, r.Height);
            float amount = Math.Clamp((value - min) / (max - min), 0, 1);
            int knob = Math.Max(2, (int)(20 * layout.Scale));
            var thumb = new Rectangle(hit.X + (int)(amount * hit.Width) - knob / 2, r.Center.Y - knob / 2, knob, knob);
            bool editing = PropertySliderHeld(key, hit, thumb);
            if (editing) {
                amount = Math.Clamp((PropertyPointer.X - hit.X) / Math.Max(1, hit.Width), 0f, 1f);
                thumb.X = hit.X + (int)(amount * hit.Width) - knob / 2;
            }
            var rail = new Rectangle(hit.X, r.Center.Y - Math.Max(1, (int)(5 * layout.Scale)), hit.Width, Math.Max(2, (int)(10 * layout.Scale)));
            MobileMenuFrame.Draw(sb, Texture("EditorSliderTrack"), rail, Color.White, layout.Scale, 6);
            sb.Draw(Texture("PlayerSliderKnob"), thumb, Color.White);
            float next = MathHelper.Lerp(min, max, amount);
            Label(sb, $"{next:0.##}{suffix}", new Rectangle(hit.Right, r.Y, r.Right - hit.Right, r.Height), .63f, true);
            if (editing) {
                if (Math.Abs(next - value) > .00001f) {
                    change(next);
                    ConstrainCustomControl(c, width, height);
                    propertyValueChanged = true;
                }
                consumed = true;
            }
        }
        void Paint(string field, JToken value) {
            var target = ControlStyle(c);
            target.Data[field] = value;
            target.InvalidateSurface();
        }
        void PaintBar(string key, string field, float initial, float min, float max) =>
            Bar(key, style?.Number(field, initial) ?? initial, min, max, v => Paint(field, v));
        void Geometry(string field, string key) {
            var dimensions = EditorDimensions(c, width, height);
            float initial = (field == "width" ? dimensions.X : dimensions.Y) / EditorDimensionUnit(c, width, height);
            Bar(key, c.Launcher?.Number(field, initial) ?? initial, .005f, 1f, v => {
                var launch = EditableLauncher(c, width, height);
                string other = field == "width" ? "height" : "width";
                if (launch.Flag("isSizeRatioLocked", true))
                    launch.Data[other] = Math.Clamp((double)v * launch.Number(other) / Math.Max(.005f, launch.Number(field)), .005, 3);
                launch.Data[field] = Math.Clamp((double)v, .005, 3);
            });
        }
        void TextureRow() {
            if (Button(Row(), T("ChooseTexture")) && propertyTextureRequest == null) {
                propertyTextureOwner = c;
                propertyTextureRequest = InventoryPngPicker.Pick();
            }
            if (!string.IsNullOrEmpty(c.CustomTexture)) Choice("Texture", T("Defaults"), () => c.CustomTexture = null);
        }
        const int perPage = 32;
        void ModIconRow() {
            if (titleBinding.Action != MobileControlAction.ModKeybind) return;
            var selected = ModKeybindArtwork.Resolve(titleBinding.Key, c.ModIconItem);
            string name = selected == null ? T("None") : Lang.GetItemNameValue(selected.Type);
            if (string.IsNullOrEmpty(c.ModIconItem)) name = selected == null ? T("Auto") : T("Auto") + " · " + name;
            if (!Button(Row(), T("ChooseModIcon") + " · " + name)) return;
            modIconChoices = ModKeybindArtwork.Choices(titleBinding.Key);
            modIconPage = Math.Max(0, Array.FindIndex(modIconChoices, i => i.FullName == c.ModIconItem)) / perPage;
        }
        if (modIconChoices is { } choices) {
            void Select(string value) {
                c.ModIconItem = value;
                modIconChoices = null;
                Changed();
            }
            int count = Math.Max(1, (choices.Length + perPage - 1) / perPage);
            if (Button(At(12, 58, 170, 42), T("Auto"))) Select("");
            if (Button(At(188, 58, 170, 42), T("None"))) Select(ModKeybindArtwork.None);
            if (Button(At(364, 58, 184, 42), T("Back"))) modIconChoices = null;
            string footer = $"{modIconPage + 1} / {count}";
            for (int i = 0; i < perPage && modIconPage * perPage + i < choices.Length; i++) {
                var item = choices[modIconPage * perPage + i];
                var cell = At(12 + i % 8 * 67, 106 + i / 8 * 56, 63, 52);
                bool held = EditorPressed(cell);
                DrawEditorSurface(sb, cell, held || c.ModIconItem == item.FullName);
                if (held) footer = Lang.GetItemNameValue(item.Type);
                ModKeybindArtwork.Draw(sb, item, cell.Center.ToVector2(), new Vector2(cell.Height * .84f), Color.White);
                if (Hit(cell)) Select(item.FullName);
            }
            if (count > 10) {
                if (Button(At(12, 338, 64, 42), "-10")) modIconPage = Math.Max(0, modIconPage - 10);
                if (Button(At(484, 338, 64, 42), "+10")) modIconPage = Math.Min(count - 1, modIconPage + 10);
            }
            if (Button(At(count > 10 ? 80 : 12, 338, count > 10 ? 52 : 100, 42), "<")) modIconPage = (modIconPage + count - 1) % count;
            Label(sb, footer, At(134, 338, 292, 42), .72f, true);
            if (Button(At(count > 10 ? 428 : 448, 338, count > 10 ? 52 : 100, 42), ">")) modIconPage = (modIconPage + 1) % count;
            return;
        }
        int pageId = available[propertyPage];
        switch (pageId) {
            case 1:
                if (button && !image) {
                    Choice("PropertyShape", gameSurface ? T("PropertyGameArtwork") : T("Property" + shape), () => {
                        var target = ControlStyle(c);
                        if (target.GameArtwork) target.Data["customShape"] = gameSurface || shape != "POLYGON";
                        string next = gameSurface ? "CIRCLE" : shape == "CIRCLE" ? "RECTANGLE" : shape == "RECTANGLE" ? "POLYGON" : "CIRCLE";
                        Paint("shape", next);
                        if (next == "POLYGON" && ControlStyle(c).Data["polygonPoints"] is not JArray { Count: >= 3 })
                            Paint("polygonPoints", JArray.Parse("[{x:0.5,y:0},{x:1,y:0.5},{x:0.5,y:1},{x:0,y:0.5}]"));
                    });
                }
                if (c.Kind is MobileCustomControlKind.Button or MobileCustomControlKind.Touchpad) {
                    Geometry("width", "PropertyWidth"); Geometry("height", "PropertyHeight");
                    bool locked = c.Launcher?.Flag("isSizeRatioLocked", true) ?? true;
                    Choice("PropertyLockRatio", T(locked ? "On" : "Off"), () => EditableLauncher(c, width, height).Data["isSizeRatioLocked"] = !locked);
                    Bar("PropertyRotation", style?.Number("rotation") ?? 0, -180, 180, v => EditableLauncher(c, width, height).Data["rotation"] = v, "°");
                } else if (c.Kind == MobileCustomControlKind.Joystick) {
                    PaintBar("PropertyKnob", "stickKnobSize", gameSurface ? .5f : .4f, .05f, 1);
                    PaintBar("Opacity", "stickOpacity", gameSurface ? 1 : .7f, 0, 1);
                } else {
                    Bar("PropertySectors", c.Launcher?.Number("sectorCount", 4) ?? 4, 4, 12, v => {
                        var launch = EditableLauncher(c, width, height);
                        launch.Data["sectorCount"] = (int)Math.Round(v);
                        MobileLauncherControl.FillDefaults(launch.Data);
                    });
                }
                break;
            case 2:
                PaintBar("Opacity", image ? "textureOpacity" : "opacity", gameSurface || image ? 1 : .35f, 0, 1);
                if (border) PaintBar("BorderOpacity", "borderOpacity", .5f, 0, 1);
                if (text) PaintBar("PropertyTextOpacity", "textOpacity", gameSurface ? 1 : .9f, 0, 1);
                if (border && !stick && !wheel && shape == "RECTANGLE") {
                    string side = style.String("cornerSide", "ALL");
                    Choice("PropertyCornerSide", T("Corner" + side), () =>
                        Paint("cornerSide", CornerSides[(Array.IndexOf(CornerSides, side) + 1) % CornerSides.Length]));
                    PaintBar("PropertyCorner", "cornerRadius", 8, 0, 80);
                } else if (border) PaintBar("PropertyStroke", "strokeWidth", 1.5f, 0, 12);
                break;
            case 3:
                ModIconRow();
                TextureRow();
                if (c.Kind is MobileCustomControlKind.Button or MobileCustomControlKind.Touchpad) {
                    bool visible = c.Launcher?.Flag("isVisible", true) ?? true;
                    Choice("PropertyVisible", T(visible ? "On" : "Off"), () => EditableLauncher(c, width, height).Data["isVisible"] = !visible);
                }
                if (c.Kind == MobileCustomControlKind.Button) {
                    bool toggle = c.Launcher?.Flag("isToggle") == true;
                    Choice("PropertyToggle", T(toggle ? "On" : "Off"), () => {
                        var launch = EditableLauncher(c, width, height);
                        launch.Data["isToggle"] = !toggle;
                        launch.Data["nativeButton"] = toggle && launch.String("keycode") == "ACTION_" + c.Action;
                    });
                }
                break;
            case 4: case 5: case 6:
                string colorField = pageId == 4 ? (image ? "textureTint" : "bgColor") : pageId == 5 ? "strokeColor" : "textColor";
                uint rgb = unchecked((uint)(style?.Data.Value<long?>(colorField) ?? (pageId == 4 && !gameSurface && !image ? 0xff2a2a2a : pageId == 5 ? 0xffaaaaaa : 0xffffffff)));
                var swatch = Row();
                sb.Draw(TextureAssets.MagicPixel.Value, swatch, new Color((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
                Label(sb, T("Property" + (image && pageId == 4 ? "textureTint" : colorField)) + $"  #{rgb & 0xffffff:X6}", swatch, .68f, true);
                for (int i = 0; i < 3; i++) {
                    int shift = 16 - i * 8;
                    Bar("Property" + "RGB"[i], (rgb >> shift) & 255, 0, 255, v =>
                        Paint(colorField, unchecked((int)((rgb & ~(255u << shift)) | 0xff000000u | ((uint)Math.Round(v) << shift)))));
                }
                if (pageId == 5 && !stick && !wheel && shape == "RECTANGLE")
                    PaintBar("PropertyStroke", "strokeWidth", 1.5f, 0, 12);
                break;
            case 7:
                int count = stick ? 4 : (int)c.Launcher.Number("sectorCount", 4);
                propertyVertex = Math.Clamp(propertyVertex, 0, count - 1);
                Choice(stick ? "Joystick" : "PropertySectors", $"{propertyVertex + 1} / {count}",
                    () => propertyVertex = (propertyVertex + 1) % count);
                if (Button(Row(), T("ChooseAction"))) OpenBindingPicker(propertyVertex);
                break;
            case 8:
                var points = (JArray)style.Data["polygonPoints"];
                if (points == null || points.Count < 3) break;
                propertyVertex = Math.Clamp(propertyVertex, 0, points.Count - 1);
                Choice("PropertyVertex", $"{propertyVertex + 1} / {points.Count}", () => propertyVertex = (propertyVertex + 1) % points.Count);
                foreach (string axis in new[]{"x","y"}) Bar("Property" + axis.ToUpperInvariant(), points[propertyVertex].Value<float>(axis), 0, 1, v => { points[propertyVertex][axis] = v; style.InvalidateSurface(); });
                if (points.Count < 64 && Button(Row(), "+")) { points.Add(new JObject { ["x"] = .5, ["y"] = .5 }); propertyVertex = points.Count - 1; style.InvalidateSurface(); Changed(); }
                if (points.Count > 3 && Button(Row(), "−")) { points.RemoveAt(propertyVertex); propertyVertex = 0; style.InvalidateSurface(); Changed(); }
                break;
        }
        var back = At(12, 338, 150, 42);
        DrawEditorFooterButton(sb, back, "Back", T("Back"));
        if (Hit(back)) touchEditorView = TouchEditorView.Edit;
        if (Button(At(232, 338, 80, 42), "<")) propertyPage = Math.Max(0, propertyPage - 1);
        Label(sb, $"{propertyPage + 1} / {pages}", At(314, 338, 150, 42), .72f, true);
        if (Button(At(468, 338, 80, 42), ">")) propertyPage = Math.Min(pages - 1, propertyPage + 1);
    }
}
