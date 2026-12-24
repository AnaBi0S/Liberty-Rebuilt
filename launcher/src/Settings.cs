using System.Collections.Generic;
using System.Globalization;

namespace LibertyRebuilt
{
    public enum Kind { Switch, Choice, Slider, Key, Text }

    public sealed class Setting
    {
        public string Tab, Group, Key, Title, About, More, Badge, Default;
        public Kind Kind;
        public string[] Values, Names;     // Choice: the stored value and what the user reads.
        public double Min, Max, Step;      // Slider.
        public string Suffix = "";
        public double Scale = 1;           // Slider: shown = stored * Scale.
        public string[] AlsoWrite;         // Other keys that take the same value.
    }

    public static class Catalog
    {
        public static readonly List<Setting> All = Build();

        static Setting Switch(string tab, string group, string key, bool on, string title, string about, string more = null, string badge = null)
        {
            return new Setting { Kind = Kind.Switch, Tab = tab, Group = group, Key = key, Default = on ? "true" : "false", Title = title, About = about, More = more, Badge = badge };
        }

        static Setting Choice(string tab, string group, string key, string fallback, string title, string about, string[] values, string[] names, string more = null, string badge = null)
        {
            return new Setting { Kind = Kind.Choice, Tab = tab, Group = group, Key = key, Default = fallback, Title = title, About = about, Values = values, Names = names, More = more, Badge = badge };
        }

        static Setting Slider(string tab, string group, string key, double fallback, double min, double max, double step, double scale, string suffix, string title, string about)
        {
            return new Setting
            {
                Kind = Kind.Slider, Tab = tab, Group = group, Key = key, Default = fallback.ToString("0.0###", CultureInfo.InvariantCulture),
                Min = min, Max = max, Step = step, Scale = scale, Suffix = suffix, Title = title, About = about
            };
        }

        static Setting KeyBind(string group, string key, string fallback, string title, string about)
        {
            return new Setting { Kind = Kind.Key, Tab = "Keyboard", Group = group, Key = "hid.keybind_" + key, Default = fallback, Title = title, About = about };
        }

        static List<Setting> Build()
        {
            const string g = "Graphics", a = "Sound", c = "Controls", s = "Game", t = "Troubleshooting";
            var list = new List<Setting>
            {
                Choice(g, "Screen", "ui.fullscreen", "true", "Screen mode", "A borderless window on the whole screen or a normal window.",
                    new[] { "true", "false" }, new[] { "Full screen", "Window" }),
                Choice(g, "Screen", "ui.window_size", "", "Window size", "Works in the window mode.",
                    new[] { "", "1280x720", "1600x900", "1920x1080", "2560x1440", "3840x2160" },
                    new[] { "Default (1280×720)", "1280×720", "1600×900", "1920×1080", "2560×1440", "3840×2160" }),
                Choice(g, "Screen", "ui.monitor", "0", "Monitor", "The monitor for the game.",
                    new[] { "0", "1", "2", "3" }, new[] { "Main", "Second", "Third", "Fourth" }),
                Switch(g, "Screen", "gpu.vsync", true, "Vertical sync", "Removes tearing.",
                    "The game counts frames by the vertical sync of the console. Without it, the picture may stutter."),
                Switch(g, "Screen", "gpu.xenos.present_letterbox", true, "Keep the proportions", "Black bars instead of stretching on screens that are not 16:9."),

                Choice(g, "Quality", "gpu.resolution_scale_x", "1", "Internal resolution", "How much sharper the picture is drawn.",
                    new[] { "1", "2", "3" }, new[] { "1× — 1280×720, as on the console", "2× — 2560×1440", "3× — 3840×2160" },
                    "The most visible and the heaviest setting. If the frame rate is low, go back to 1×. Above 1×, a thin frame may appear around the radar."),
                Choice(g, "Quality", "gpu.anisotropic_override", "3", "Anisotropic filtering", "Sharp roads and walls at a low angle.",
                    new[] { "-1", "0", "1", "2", "3", "4", "5" }, new[] { "As the game decides", "Turned off", "1×", "2×", "4×", "8×", "16×" }),
                Choice(g, "Quality", "gpu.xenos.swap_post_effect", "none", "Anti-aliasing", "An extra FXAA filter over the picture.",
                    new[] { "none", "fxaa", "fxaa_extreme" }, new[] { "None", "FXAA", "FXAA, stronger" }),

                Choice(g, "Output", "gpu.driver", "any", "Graphics API", "What the game draws with.",
                    new[] { "any", "d3d12", "vulkan" }, new[] { "Automatic (Direct3D 12)", "Direct3D 12", "Vulkan" }),
                Switch(g, "Output", "gpu.xenos.async_shader_compilation", true, "Build shaders in the background", "Less stutter when an effect appears for the first time.",
                    "While a shader is built, an object may be missing for a moment. Built shaders are kept on the disk."),

                Switch(a, "Volume", "apu.mute", false, "Mute", "Turns off all sound of the game."),
                Slider(a, "Volume", "apu.gain", 1, 0, 2, 0.05, 100, " %", "Overall volume", "The volume of the whole game."),
                Switch(a, "Volume", "apu.mute_unfocused", false, "Silent in the background", "No sound while the window of the game is not active."),
                Switch(a, "Output", "apu.force_stereo", false, "Stereo only", "Mix the surround sound into two channels.",
                    "Turn it on if voices are hard to hear in headphones."),
                Slider(a, "Output", "apu.center", 1, 0, 2, 0.05, 100, " %", "Center channel", "Voices on surround speakers."),

                Switch(c, "Gamepad", "hid.vibration", true, "Vibration", "Recoil and collisions."),
                Slider(c, "Gamepad", "hid.left_stick_deadzone", 0, 0, 0.5, 0.01, 100, " %", "Dead zone of the left stick", "Raise it if the character walks by itself."),
                Slider(c, "Gamepad", "hid.right_stick_deadzone", 0, 0, 0.5, 0.01, 100, " %", "Dead zone of the right stick", "Raise it if the camera drifts."),
                Switch(c, "Gamepad", "hid.background_input", false, "Gamepad in the background", "Accept buttons while the window of the game is not active."),
                Switch(c, "Keyboard and mouse", "hid.mnk_mode", true, "Play with the keyboard", "Keys stand in for the buttons of a gamepad.",
                    "The keys are on the tab “Keyboard”."),
                Switch(c, "Keyboard and mouse", "hid.mnk_mouse", true, "Mouse moves the camera", "The mouse stands in for the right stick."),
                Slider(c, "Keyboard and mouse", "hid.mnk_sensitivity", 1, 0.1, 5, 0.1, 1, "×", "Mouse sensitivity", "How fast the camera turns."),

                Choice(s, "Language", "kernel.user_language", "1", "Console language", "The game takes the language of its texts from the console.",
                    new[] { "1", "3", "4", "5", "6" }, new[] { "English", "Deutsch", "Français", "Español", "Italiano" },
                    "The game for the Xbox 360 has no Russian of its own. On translated discs the Russian text usually stands in for English: keep English to see it."),
                Switch(s, "Mods", "title.game_vfs_overlay", false, "Mods folder", "Files in the folder mods replace files of the game.",
                    "The files must have the format of the Xbox 360 version, mods for the PC do not fit."),

                Choice(t, "Diagnostics", "log.level", "info", "Log details", "Logs are in the folder game\\logs.",
                    new[] { "warn", "info", "debug" }, new[] { "Warnings only", "Normal", "Detailed" }),
                Choice(t, "Graphics", "gpu.xenos.readback_resolve", "none", "Read the picture back", "Try it if reflections or phone photos are missing.",
                    new[] { "none", "fast", "full" }, new[] { "None", "Fast", "Full (slow)" }),
                Choice(t, "Graphics", "gpu.d3d12.render_target_path", "", "Buffer emulation", "Try it if there are stripes or garbage on the screen.",
                    new[] { "", "rtv", "rov" }, new[] { "Automatic", "RTV (faster)", "ROV (more exact)" }),
                Switch(t, "Graphics", "gpu.xenos.store_shaders", true, "Shader cache", "Keep built shaders between runs."),
                Switch(t, "Graphics", "gpu.d3d12.use_fuzzy_alpha_epsilon", false, "Soft comparison of transparency", "Removes flickering leaves and fences on NVIDIA cards."),

                KeyBind("Movement", "lstick_up", "W", "Forward", "Left stick up"),
                KeyBind("Movement", "lstick_down", "S", "Back", "Left stick down"),
                KeyBind("Movement", "lstick_left", "A", "Left", "Left stick left"),
                KeyBind("Movement", "lstick_right", "D", "Right", "Left stick right"),
                KeyBind("Movement", "a", "Shift,Return", "Run / confirm", "Button A"),
                KeyBind("Movement", "x", "Space", "Jump / handbrake", "Button X"),
                KeyBind("Movement", "lstick_press", "C", "Crouch / horn", "Left stick press"),
                KeyBind("Actions", "right_trigger", "LMB", "Fire / gas", "Right trigger"),
                KeyBind("Actions", "left_trigger", "RMB", "Aim / brake", "Left trigger"),
                KeyBind("Actions", "y", "F", "Enter a vehicle", "Button Y"),
                KeyBind("Actions", "b", "R,Backspace", "Reload / back", "Button B"),
                KeyBind("Actions", "right_shoulder", "Q", "Cover", "Right bumper"),
                KeyBind("Actions", "left_shoulder", "E", "Action", "Left bumper"),
                KeyBind("Camera", "rstick_up", "Numpad8", "Camera up", "Right stick up"),
                KeyBind("Camera", "rstick_down", "Numpad2", "Camera down", "Right stick down"),
                KeyBind("Camera", "rstick_left", "Numpad4", "Camera left", "Right stick left"),
                KeyBind("Camera", "rstick_right", "Numpad6", "Camera right", "Right stick right"),
                KeyBind("Camera", "rstick_press", "MMB", "Look back", "Right stick press"),
                KeyBind("Camera", "back", "V", "Change camera", "Button Back"),
                KeyBind("Menu and phone", "start", "Escape", "Pause", "Button Start"),
                KeyBind("Menu and phone", "dpad_up", "Up", "Phone / up", "D-pad up"),
                KeyBind("Menu and phone", "dpad_down", "Down", "Down", "D-pad down"),
                KeyBind("Menu and phone", "dpad_left", "Left", "Previous weapon / left", "D-pad left"),
                KeyBind("Menu and phone", "dpad_right", "Right", "Next weapon / right", "D-pad right")
            };
            foreach (var item in list)
                if (item.Key == "gpu.resolution_scale_x") item.AlsoWrite = new[] { "gpu.resolution_scale_y" };
            return list;
        }

        // Everything here that the user reads, for the check of the translations.
        public static List<string> Texts()
        {
            var texts = new List<string>();
            foreach (var s in All)
            {
                texts.AddRange(new[] { s.Tab, s.Group, s.Title, s.About, s.More, s.Badge });
                if (s.Names != null) texts.AddRange(s.Names);
            }
            texts.RemoveAll(t => string.IsNullOrEmpty(t));
            return texts;
        }

        // The raw TOML for a value typed as the setting stores it.
        public static void Store(TomlFile file, Setting s, string value)
        {
            if (s.Key == "ui.window_size")
            {
                // Not ui.resolution: that one also changes the video mode that the console reports to the game.
                string[] size = value.Split('x');
                if (size.Length == 2) { file.SetRaw("ui.window_width", size[0]); file.SetRaw("ui.window_height", size[1]); }
                else { file.Remove("ui.window_width"); file.Remove("ui.window_height"); }
                return;
            }
            var keys = new List<string> { s.Key };
            if (s.AlsoWrite != null) keys.AddRange(s.AlsoWrite);
            foreach (string key in keys)
            {
                double number;
                if (s.Key == "title.game_vfs_overlay")
                {
                    if (value == "true") file.SetText(key, Paths.Mods); else file.Remove(key);
                }
                else if (value == "true" || value == "false") file.SetBool(key, value == "true");
                else if (s.Kind != Kind.Key && s.Kind != Kind.Text && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) file.SetRaw(key, value);
                else file.SetText(key, value);
            }
        }

        public static string Read(TomlFile file, Setting s)
        {
            if (s.Key == "ui.window_size") return file.Has("ui.window_width") ? file.Get("ui.window_width", "") + "x" + file.Get("ui.window_height", "") : "";
            if (s.Key == "title.game_vfs_overlay") return file.Get(s.Key, "").Length > 0 ? "true" : "false";
            return file.Get(s.Key, s.Default);
        }
    }

    public static class Defaults
    {
        // The settings whose default here differs from the default of the SDK.
        public static void Write()
        {
            var file = new TomlFile(Paths.GameConfig);
            foreach (var s in Catalog.All)
                if (!file.Has(s.Key) && (s.Kind == Kind.Key || s.Key == "hid.mnk_mode" || s.Key == "hid.mnk_mouse")) Catalog.Store(file, s, s.Default);
            file.Save();
        }
    }
}
