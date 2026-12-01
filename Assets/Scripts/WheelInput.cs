using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

public class WheelInput : MonoBehaviour
{
    const string Lib = "SDL3";
    const uint Joystick = 0x200;
    [DllImport(Lib)] static extern int SDL_InitSubSystem(uint flags);
    [DllImport(Lib)] static extern void SDL_QuitSubSystem(uint flags);
    [DllImport(Lib)] static extern void SDL_PumpEvents();
    [DllImport(Lib)] static extern void SDL_FlushEvents(uint first, uint last);
    [DllImport(Lib)] static extern int SDL_NumJoysticks();
    [DllImport(Lib)] static extern IntPtr SDL_JoystickOpen(int index);
    [DllImport(Lib)] static extern void SDL_JoystickClose(IntPtr device);
    [DllImport(Lib)] static extern int SDL_JoystickGetAttached(IntPtr device);
    [DllImport(Lib)] static extern IntPtr SDL_JoystickName(IntPtr device);
    [DllImport(Lib)] static extern ushort SDL_JoystickGetVendor(IntPtr device);
    [DllImport(Lib)] static extern int SDL_JoystickNumAxes(IntPtr device);
    [DllImport(Lib)] static extern short SDL_JoystickGetAxis(IntPtr device, int axis);
    [DllImport(Lib)] static extern void SDL_JoystickUpdate();

    [Serializable] public class Axis { public string device; public int index, rest, end; }
    [Serializable] public class Profile { public Axis[] axes = new Axis[3]; }
    const string Key = "WheelAxes.v1";
    readonly Dictionary<string, IntPtr> devices = new Dictionary<string, IntPtr>();
    readonly List<Axis> neutral = new List<Axis>();
    Profile profile;
    bool steeringOnly;
    int step = -1;

    static bool Same(Axis a, Axis b) => a != null && b != null && a.device == b.device && a.index == b.index;
    bool PedalsShareAxis() => Same(profile.axes[1], profile.axes[2]);
    bool HasConflict() => Same(profile.axes[0], profile.axes[1]) || Same(profile.axes[0], profile.axes[2]) || PedalsShareAxis();

    bool initialized;
    string message;
    Rigidbody carBody;
    bool vrRequested;
    float nextDiagnosticUpdate;
    string diagnosticText = "";
    Vector3 lastInput;
    static readonly string[] prompts = { "Поставьте руль прямо и отпустите педали", "Поверните руль до упора вправо и удерживайте", "Верните руль в центр и полностью нажмите только газ", "Отпустите газ и полностью нажмите только тормоз" };

    // Свойство для проверки, готов ли руль к работе
    public bool IsReady => step < 0 && Ready();

    void Start()
    {
        carBody = GetComponent<Rigidbody>();
        vrRequested = Array.IndexOf(Environment.GetCommandLineArgs(), "-vr") >= 0;
        initialized = SDL_InitSubSystem(Joystick) == 0;
        if (!initialized) { Debug.LogWarning("Не удалось открыть ввод SDL."); return; }
        Scan();
        profile = JsonUtility.FromJson<Profile>(PlayerPrefs.GetString(Key, "{}"));
        if (Ready() && HasConflict()) BeginConflictRepair();
        if (!Ready() && devices.Count > 0) step = 0;
    }

    void Scan()
    {
        foreach (var handle in devices.Values) SDL_JoystickClose(handle);
        devices.Clear();
        SDL_PumpEvents();
        for (int i = 0; i < SDL_NumJoysticks(); i++)
        {
            var handle = SDL_JoystickOpen(i);
            if (handle == IntPtr.Zero) continue;
            string name = Marshal.PtrToStringUTF8(SDL_JoystickName(handle)) ?? "USB";

            // Игнорируем Logitech, как и было в твоем коде
            if (SDL_JoystickGetVendor(handle) == 0x046d || name.IndexOf("Logitech", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                SDL_JoystickClose(handle);
                continue;
            }
            string id = name;
            for (int n = 2; devices.ContainsKey(id); n++) id = name + " #" + n;
            devices.Add(id, handle);
            Debug.Log("Устройство ввода: " + id + ", осей: " + SDL_JoystickNumAxes(handle));
        }
    }

    void Update()
    {
        if (!initialized) return;
        SDL_PumpEvents();
        SDL_JoystickUpdate();
        SDL_FlushEvents(0x600, 0x6ff);

        if (Input.GetKeyDown(KeyCode.F2)) { steeringOnly = false; Scan(); step = 0; message = ""; }
        else if (step >= 0 && Input.GetKeyDown(KeyCode.Return)) Capture();
    }

    void BeginConflictRepair()
    {
        steeringOnly = !PedalsShareAxis();
        step = 0;
    }

    bool Ready()
    {
        if (profile?.axes == null || profile.axes.Length != 3) return false;
        foreach (var a in profile.axes)
            if (a == null || string.IsNullOrEmpty(a.device) || !devices.TryGetValue(a.device, out var handle)
                || SDL_JoystickGetAttached(handle) == 0 || a.index < 0 || a.index >= SDL_JoystickNumAxes(handle) || a.end == a.rest) return false;
        return true;
    }

    float Value(int slot)
    {
        var a = profile.axes[slot];
        float v = (SDL_JoystickGetAxis(devices[a.device], a.index) - a.rest) / (float)(a.end - a.rest);
        return Mathf.Abs(v) < 0.025f ? 0f : Mathf.Clamp(v, -1f, 1f);
    }

    public void Read(out float turn, out float gas, out float brake)
    {
        turn = gas = brake = 0f;
        lastInput = Vector3.zero;
        if (step >= 0 || !Ready()) return;
        if (HasConflict()) { BeginConflictRepair(); return; }

        turn = Value(0);
        turn *= 1.7f - 0.7f * Mathf.Abs(turn); // Усиление отклика
        gas = Mathf.Max(0f, Value(1));
        brake = Mathf.Max(0f, Value(2));
        lastInput = new Vector3(turn, gas, brake);
    }

    void Capture()
    {
        if (step == 0)
        {
            Scan();
            SDL_JoystickUpdate();
            neutral.Clear();
            foreach (var pair in devices)
                for (int i = 0; i < SDL_JoystickNumAxes(pair.Value); i++)
                    neutral.Add(new Axis { device = pair.Key, index = i, rest = SDL_JoystickGetAxis(pair.Value, i) });
            if (neutral.Count == 0) { message = "Оси не обнаружены. Проверьте устройства в joy.cpl."; return; }
            if (!steeringOnly) profile = new Profile();
        }
        else
        {
            int largest = 2500;
            Axis chosen = null;
            foreach (var a in neutral)
            {
                if (step == 1 && steeringOnly && (Same(a, profile.axes[1]) || Same(a, profile.axes[2]))) continue;
                if (step > 1 && Same(a, profile.axes[0])) continue;
                if (step == 3 && Same(a, profile.axes[1])) continue;
                var h = devices[a.device];
                if (SDL_JoystickGetAttached(h) == 0) continue;
                int value = SDL_JoystickGetAxis(h, a.index);
                int delta = Math.Abs(value - a.rest);
                if (delta <= largest) continue;
                largest = delta;
                chosen = new Axis { device = a.device, index = a.index, rest = a.rest, end = value };
            }
            if (chosen == null)
            {
                message = "Свободная ось не обнаружена. Проверьте, что руль, газ и тормоз видны как отдельные оси в joy.cpl.";
                return;
            }
            profile.axes[step - 1] = chosen;
        }
        message = "";
        step++;
        if (step == 4 || (steeringOnly && step == 2))
        {
            PlayerPrefs.SetString(Key, JsonUtility.ToJson(profile));
            PlayerPrefs.Save();
            steeringOnly = false;
            step = -1;
        }
    }

    void OnGUI()
    {
        if (Event.current.type == EventType.Layout && Time.unscaledTime >= nextDiagnosticUpdate)
        {
            nextDiagnosticUpdate = Time.unscaledTime + 0.1f;
            RefreshDiagnostics();
        }

        float width = Mathf.Min(540f, Screen.width - 36f);
        GUILayout.BeginArea(new Rect(18, 18, width, Screen.height - 36f));
        GUILayout.BeginVertical(GUI.skin.box);
        GUILayout.Label(diagnosticText, GUI.skin.textArea);

        if (step >= 0)
        {
            GUILayout.Label("Настройка руля и педалей");
            if (steeringOnly) GUILayout.Label("Исправление оси руля. Настройки педалей сохранены.");
            GUILayout.Label(prompts[step]);
            if (GUILayout.Button("Запомнить положение (Enter)")) Capture();
            GUILayout.Label(message);
        }
        GUILayout.EndVertical();
        GUILayout.EndArea();
    }

    void RefreshDiagnostics()
    {
        string wheelStatus = !initialized ? "SDL недоступен" : step >= 0 ? $"калибровка, шаг {step + 1}" :
            Ready() ? "оси готовы" : "оси недоступны (F2 — настройка)";
        string devicesText = devices.Count == 0 ? "устройства не найдены" : string.Join(", ", devices.Keys);
        float speed = carBody == null ? 0f : Vector3.Dot(carBody.linearVelocity, carBody.rotation * Vector3.forward) * 3.6f;

        diagnosticText = $"MOZA: {wheelStatus} | {devicesText}\n" +
            $"Руль {lastInput.x:P0}   Газ {lastInput.y:P0}   Тормоз {lastInput.z:P0}   {speed:F0} км/ч\n";
    }

    void OnDestroy()
    {
        foreach (var handle in devices.Values) SDL_JoystickClose(handle);
        if (initialized) SDL_QuitSubSystem(Joystick);
    }
}