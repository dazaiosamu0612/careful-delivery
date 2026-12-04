using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

public class WheelInput : MonoBehaviour
{
    const string Lib = "SDL3";
    const uint Joystick = 0x200;
    const string Key = "WheelAxes.v1";

    [DllImport(Lib)][return: MarshalAs(UnmanagedType.I1)] static extern bool SDL_InitSubSystem(uint flags);
    [DllImport(Lib)] static extern void SDL_QuitSubSystem(uint flags);
    [DllImport(Lib)] static extern void SDL_PumpEvents();
    [DllImport(Lib)] static extern void SDL_FlushEvents(uint first, uint last);
    [DllImport(Lib)] static extern IntPtr SDL_GetJoysticks(out int count);
    [DllImport(Lib)] static extern IntPtr SDL_OpenJoystick(uint instanceId);
    [DllImport(Lib)] static extern void SDL_CloseJoystick(IntPtr joystick);
    [DllImport(Lib)][return: MarshalAs(UnmanagedType.I1)] static extern bool SDL_JoystickConnected(IntPtr joystick);
    [DllImport(Lib)] static extern IntPtr SDL_GetJoystickName(IntPtr joystick);
    [DllImport(Lib)] static extern int SDL_GetNumJoystickAxes(IntPtr joystick);
    [DllImport(Lib)] static extern short SDL_GetJoystickAxis(IntPtr joystick, int axis);
    [DllImport(Lib)] static extern void SDL_free(IntPtr mem);

    [Serializable] public class Axis { public string device; public int index, rest, end; }
    [Serializable] public class Profile { public Axis[] axes = new Axis[3]; }

    readonly Dictionary<string, IntPtr> devices = new Dictionary<string, IntPtr>();
    readonly List<Axis> neutral = new List<Axis>();
    Profile profile;
    bool steeringOnly;
    int step = -1;
    bool initialized;

    static bool Same(Axis a, Axis b) => a != null && b != null && a.device == b.device && a.index == b.index;
    bool HasAxes() => profile != null && profile.axes != null && profile.axes.Length == 3;
    bool PedalsShared() => HasAxes() && Same(profile.axes[1], profile.axes[2]);
    bool HasConflict() => HasAxes() && (Same(profile.axes[0], profile.axes[1]) || Same(profile.axes[0], profile.axes[2]) || PedalsShared());

    public bool IsReady => initialized && step < 0 && Ready();

    void Start()
    {
        try { initialized = SDL_InitSubSystem(Joystick); }
        catch { initialized = false; }
        if (!initialized) return;

        Scan();
        profile = JsonUtility.FromJson<Profile>(PlayerPrefs.GetString(Key, "{}"));
        if (!HasAxes()) profile = new Profile { axes = new Axis[3] };
        if (Ready() && HasConflict()) { steeringOnly = !PedalsShared(); step = 0; }
        else if (!Ready() && devices.Count > 0) step = 0;
    }

    void Scan()
    {
        foreach (var h in devices.Values) if (h != IntPtr.Zero) SDL_CloseJoystick(h);
        devices.Clear();
        SDL_PumpEvents();

        IntPtr listPtr = SDL_GetJoysticks(out int count);
        if (listPtr == IntPtr.Zero || count <= 0) { if (listPtr != IntPtr.Zero) SDL_free(listPtr); return; }

        try
        {
            int[] ids = new int[count];
            Marshal.Copy(listPtr, ids, 0, count);
            for (int i = 0; i < count; i++)
            {
                var h = SDL_OpenJoystick(unchecked((uint)ids[i]));
                if (h == IntPtr.Zero) continue;
                IntPtr namePtr = SDL_GetJoystickName(h);
                string name = namePtr != IntPtr.Zero ? (Marshal.PtrToStringUTF8(namePtr) ?? "USB") : "USB";
                string id = name;
                for (int n = 2; devices.ContainsKey(id); n++) id = name + " #" + n;
                devices.Add(id, h);
            }
        }
        finally { SDL_free(listPtr); }
    }

    void Update()
    {
        if (!initialized) return;
        SDL_PumpEvents();
        SDL_FlushEvents(0x600, 0x6ff);
        if (Input.GetKeyDown(KeyCode.F2)) { steeringOnly = false; Scan(); step = devices.Count > 0 ? 0 : -1; }
        else if (step >= 0 && Input.GetKeyDown(KeyCode.Return)) Capture();
    }

    bool Ready()
    {
        if (!HasAxes()) return false;
        foreach (var a in profile.axes)
            if (a == null || string.IsNullOrEmpty(a.device) || !devices.TryGetValue(a.device, out var h)
                || h == IntPtr.Zero || !SDL_JoystickConnected(h) || a.index < 0
                || a.index >= SDL_GetNumJoystickAxes(h) || a.end == a.rest) return false;
        return true;
    }

    float Value(int slot)
    {
        var a = profile.axes[slot];
        int denom = a.end - a.rest;
        if (denom == 0) return 0f;
        float v = (SDL_GetJoystickAxis(devices[a.device], a.index) - a.rest) / (float)denom;
        return Mathf.Abs(v) < 0.025f ? 0f : Mathf.Clamp(v, -1f, 1f);
    }

    public void Read(out float turn, out float gas, out float brake)
    {
        turn = gas = brake = 0f;
        if (!initialized || step >= 0 || !Ready()) return;
        if (HasConflict()) { steeringOnly = !PedalsShared(); step = 0; return; }
        turn = Value(0);
        turn *= 1.7f - 0.7f * Mathf.Abs(turn);
        gas = Mathf.Max(0f, Value(1));
        brake = Mathf.Max(0f, Value(2));
    }

    void Capture()
    {
        if (step == 0)
        {
            Scan();
            SDL_PumpEvents();
            neutral.Clear();
            foreach (var pair in devices)
            {
                if (pair.Value == IntPtr.Zero || !SDL_JoystickConnected(pair.Value)) continue;
                int axes = SDL_GetNumJoystickAxes(pair.Value);
                for (int i = 0; i < axes; i++)
                    neutral.Add(new Axis { device = pair.Key, index = i, rest = SDL_GetJoystickAxis(pair.Value, i) });
            }
            if (neutral.Count == 0) return;
            if (!steeringOnly) profile = new Profile { axes = new Axis[3] };
        }
        else
        {
            int largest = 2500;
            Axis chosen = null;
            foreach (var a in neutral)
            {
                if (step == 1 && steeringOnly && HasAxes() && (Same(a, profile.axes[1]) || Same(a, profile.axes[2]))) continue;
                if (step > 1 && HasAxes() && Same(a, profile.axes[0])) continue;
                if (step == 3 && HasAxes() && Same(a, profile.axes[1])) continue;
                if (!devices.TryGetValue(a.device, out var h) || h == IntPtr.Zero || !SDL_JoystickConnected(h)) continue;
                int val = SDL_GetJoystickAxis(h, a.index);
                int delta = Math.Abs(val - a.rest);
                if (delta <= largest) continue;
                largest = delta;
                chosen = new Axis { device = a.device, index = a.index, rest = a.rest, end = val };
            }
            if (chosen == null) return;
            profile.axes[step - 1] = chosen;
        }

        step++;
        if (step == 4 || (steeringOnly && step == 2))
        {
            PlayerPrefs.SetString(Key, JsonUtility.ToJson(profile));
            PlayerPrefs.Save();
            steeringOnly = false;
            step = -1;
        }
    }

    void OnDestroy()
    {
        foreach (var h in devices.Values) if (h != IntPtr.Zero) SDL_CloseJoystick(h);
        devices.Clear();
        if (initialized) SDL_QuitSubSystem(Joystick);
    }
}