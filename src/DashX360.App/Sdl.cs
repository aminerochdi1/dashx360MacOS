using Avalonia.Platform;
using SDL;
using static SDL.SDL3;

namespace DashX360.App;

/// <summary>Game controllers and sounds through SDL. All calls come from the UI thread.</summary>
public sealed unsafe class Sdl : IDisposable
{
    private const short StickThreshold = 18000;
    private static readonly TimeSpan RepeatDelay = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan RepeatInterval = TimeSpan.FromMilliseconds(110);

    private static readonly (SDL_GamepadButton Button, Command Command)[] Buttons =
    [
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_UP, Command.Up),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_DOWN, Command.Down),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_LEFT, Command.Left),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_RIGHT, Command.Right),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_SOUTH, Command.Select),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_EAST, Command.Back),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_WEST, Command.X),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_NORTH, Command.Y),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_LEFT_SHOULDER, Command.PreviousTab),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_RIGHT_SHOULDER, Command.NextTab),
    ];

    /// <summary>The recordings differ by up to 19 dB. These bring the frequent ones down to the level of the quiet ones.</summary>
    private static readonly Dictionary<string, float> Levels = new()
    {
        ["blade0"] = 0.22f, ["blade1"] = 0.22f, ["blade2"] = 0.22f, ["blade3"] = 0.22f,
        ["hover"] = 0.35f, ["select"] = 0.5f, ["back"] = 0.5f,
        ["metro-tab"] = 0.49f, ["metro-select"] = 0.16f, ["metro-menu"] = 0.3f, ["metro-back"] = 0.17f,
    };

    private readonly bool _gamepads;
    private readonly SDL_AudioDeviceID _speaker;
    private readonly Dictionary<uint, nint> _open = [];
    private readonly Dictionary<Command, DateTime> _held = [];
    private readonly Dictionary<string, (nint Stream, byte[] Data)> _sounds = [];
    private bool _wasActive;

    /// <summary>Left stick, from -1 to 1. Down is positive.</summary>
    public (double X, double Y) Stick { get; private set; }
    /// <summary>The left shoulder button is down.</summary>
    public bool WheelHeld { get; private set; }

    public Sdl()
    {
        SDL_SetMainReady();
        SDL_SetHint(SDL_HINT_JOYSTICK_ALLOW_BACKGROUND_EVENTS, "1"u8); // SDL has no window here, so it cannot track focus
        _gamepads = SDL_Init(SDL_InitFlags.SDL_INIT_GAMEPAD);
        if (!_gamepads) Log.Write($"Controllers are off: {SDL_GetError()}");
        if (SDL_Init(SDL_InitFlags.SDL_INIT_AUDIO)) _speaker = SDL_OpenAudioDevice(SDL_AUDIO_DEVICE_DEFAULT_PLAYBACK, null);
        if (_speaker == 0) Log.Write($"Sounds are off: {SDL_GetError()}");
        else Log.Write("Sounds are on");
        if (_speaker != 0) foreach (var name in (string[])["open", "select", "menu", "back", "hover", "blade0", "blade1", "blade2", "blade3",
            "metro-tab", "metro-select", "metro-menu", "metro-back", "metro-hover"]) LoadSound("Sounds", name);
    }

    /// <summary>Returns the commands to run now. While inactive it only tracks buttons, so a press made in a game does nothing here.</summary>
    public IReadOnlyList<Command> Poll(bool active, DateTime now)
    {
        if (!_gamepads) return [];
        SDL_Event ignored;
        while (SDL_PollEvent(&ignored)) { }
        RefreshGamepads();

        var down = new HashSet<Command>();
        Stick = default;
        foreach (var handle in _open.Values)
        {
            var pad = (SDL_Gamepad*)handle;
            foreach (var (button, command) in Buttons)
                if (SDL_GetGamepadButton(pad, button)) down.Add(command);
            int x = SDL_GetGamepadAxis(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTX), y = SDL_GetGamepadAxis(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTY);
            if (Math.Abs(x) + Math.Abs(y) > (Math.Abs(Stick.X) + Math.Abs(Stick.Y)) * short.MaxValue) Stick = (x / (double)short.MaxValue, y / (double)short.MaxValue);
            if (Math.Max(Math.Abs(x), Math.Abs(y)) > StickThreshold)
                down.Add(Math.Abs(x) > Math.Abs(y) ? x < 0 ? Command.Left : Command.Right : y < 0 ? Command.Up : Command.Down);
        }

        WheelHeld = down.Contains(Command.PreviousTab);
        var result = new List<Command>();
        foreach (var command in _held.Keys.Where(c => !down.Contains(c)).ToList()) _held.Remove(command);
        foreach (var command in down)
        {
            if (!_held.TryGetValue(command, out var next))
            {
                _held[command] = active && _wasActive ? now + RepeatDelay : DateTime.MaxValue;
                if (active && _wasActive) result.Add(command);
            }
            else if (!active) _held[command] = DateTime.MaxValue; // must be released before it counts again
            else if (command is Command.Up or Command.Down && now >= next)
            {
                _held[command] = now + RepeatInterval;
                result.Add(command);
            }
        }
        _wasActive = active;
        return result;
    }

    private void RefreshGamepads()
    {
        int count;
        var ids = SDL_GetGamepads(&count);
        var present = new HashSet<uint>();
        for (var i = 0; ids != null && i < count; i++)
        {
            var id = (uint)ids[i];
            present.Add(id);
            if (_open.ContainsKey(id)) continue;
            var pad = SDL_OpenGamepad(ids[i]);
            if (pad == null) continue; // tried again on the next poll
            _open[id] = (nint)pad;
            Log.Write($"Controller connected: {SDL_GetGamepadName(pad)}");
        }
        SDL_free(ids);
        foreach (var id in _open.Keys.Where(id => !present.Contains(id)).ToList())
        {
            SDL_CloseGamepad((SDL_Gamepad*)_open[id]);
            _open.Remove(id);
            Log.Write("Controller disconnected");
        }
    }

    private void LoadSound(string folder, string name)
    {
        var address = new Uri($"avares://DashX360/Assets/{folder}/{name}.wav");
        if (!AssetLoader.Exists(address)) return;
        using var asset = AssetLoader.Open(address);
        var file = new byte[asset.Length];
        asset.ReadExactly(file);
        SDL_AudioSpec spec;
        byte* samples;
        uint length;
        fixed (byte* start = file)
            if (!SDL_LoadWAV_IO(SDL_IOFromConstMem((nint)start, (nuint)file.Length), true, &spec, &samples, &length)) return;
        var data = new ReadOnlySpan<byte>(samples, (int)length).ToArray();
        SDL_free(samples);
        var stream = SDL_CreateAudioStream(&spec, null);
        if (stream != null && SDL_BindAudioStream(_speaker, stream)) _sounds[name] = ((nint)stream, data);
    }

    /// <summary>Film sounds are large, so each is loaded when it is first played.</summary>
    public void PlayFilm(string id, float gain)
    {
        if (_speaker != 0 && !_sounds.ContainsKey(id)) LoadSound("Startup", id);
        Play(id, gain);
    }

    public void Play(string name, float gain)
    {
        if (!_sounds.TryGetValue(name, out var sound)) return;
        var stream = (SDL_AudioStream*)sound.Stream;
        SDL_ClearAudioStream(stream);
        SDL_SetAudioStreamGain(stream, gain * Levels.GetValueOrDefault(name, 1));
        fixed (byte* data = sound.Data) SDL_PutAudioStreamData(stream, (nint)data, sound.Data.Length);
        SDL_FlushAudioStream(stream);
    }

    public void Dispose() => SDL_Quit();
}
