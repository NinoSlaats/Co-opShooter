using UnityEngine;
using UnityEngine.InputSystem;

// Leest de knoppen van één speler: toetsenbord+muis, een controller, of allebei.
// De GameManager stelt dit automatisch in (1 speler = allebei, co-op = speler 1 toetsenbord,
// speler 2 controller). Wordt automatisch toegevoegd aan de Player, je hoeft niets te doen.
//
// PlayStation-controller:
//   Linker stick = lopen        Rechter stick = kijken
//   R2 = schieten               L2 = richten
//   Kruisje = springen          L3 (stick indrukken) = sprinten
//   Vierkant = herladen         Driehoek = oprapen / kopen
//   R1 = wapen wisselen         L1 = granaat
//   R3 (stick indrukken) = mes  Share ingedrukt = scoreboard + kaart
//   D-pad omhoog = pingen
public enum PlayerInputMode { KeyboardMouse, Gamepad, Both }

public class PlayerInputSource : MonoBehaviour
{
    public PlayerInputMode mode = PlayerInputMode.Both;
    public int gamepadIndex = 0;              // 0 = eerste aangesloten controller

    [Header("Controller")]
    public float stickDeadzone = 0.15f;       // kleine stickbewegingen negeren
    public float gamepadLookSpeed = 160f;     // graden per seconde bij stick helemaal opzij

    // ---------- Wat gebruik je nu? (voor de knoppen die in beeld staan) ----------

    // true = de laatste invoer kwam van een controller, false = van toetsenbord of muis
    public static bool UsingGamepad { get; private set; }
    private static int lastCheckedFrame = -1;

    // Eén keer per frame kijken welk apparaat het laatst gebruikt is
    public static void UpdateLastDevice()
    {
        if (lastCheckedFrame == Time.frameCount) return;
        lastCheckedFrame = Time.frameCount;

        Keyboard kb = Keyboard.current;
        Mouse ms = Mouse.current;
        bool keyboardUsed = (kb != null && kb.anyKey.wasPressedThisFrame)
                            || (ms != null && (ms.leftButton.wasPressedThisFrame || ms.rightButton.wasPressedThisFrame
                                               || ms.delta.ReadValue().sqrMagnitude > 25f));
        if (keyboardUsed) { UsingGamepad = false; return; }

        foreach (Gamepad pad in Gamepad.all)
        {
            if (pad.leftStick.ReadValue().sqrMagnitude > 0.25f || pad.rightStick.ReadValue().sqrMagnitude > 0.25f
                || pad.buttonSouth.wasPressedThisFrame || pad.buttonNorth.wasPressedThisFrame
                || pad.buttonEast.wasPressedThisFrame || pad.buttonWest.wasPressedThisFrame
                || pad.startButton.wasPressedThisFrame || pad.selectButton.wasPressedThisFrame
                || pad.rightTrigger.wasPressedThisFrame || pad.leftTrigger.wasPressedThisFrame
                || pad.rightShoulder.wasPressedThisFrame || pad.leftShoulder.wasPressedThisFrame
                || pad.dpad.ReadValue().sqrMagnitude > 0.25f)
            {
                UsingGamepad = true;
                return;
            }
        }
    }

    // Moet deze speler controller-knoppen in beeld zien?
    public bool ShowGamepadKeys
    {
        get
        {
            switch (mode)
            {
                case PlayerInputMode.Gamepad: return true;
                case PlayerInputMode.KeyboardMouse: return false;
                default: return UsingGamepad;   // allebei mogelijk: wat je het laatst gebruikte
            }
        }
    }

    // Knopnaam voor deze speler, bijv. Key("E", "Driehoek")
    public string Key(string keyboardKey, string padKey) => ShowGamepadKeys ? padKey : keyboardKey;

    public bool UsesKeyboardMouse => mode != PlayerInputMode.Gamepad;
    public bool UsesGamepad => mode != PlayerInputMode.KeyboardMouse;

    public Gamepad Pad
    {
        get
        {
            if (!UsesGamepad) return null;
            var all = Gamepad.all;
            return gamepadIndex < all.Count ? all[gamepadIndex] : null;
        }
    }

    Keyboard Kb => UsesKeyboardMouse ? Keyboard.current : null;
    Mouse Ms => UsesKeyboardMouse ? Mouse.current : null;
    bool MouseActive => Ms != null && Cursor.lockState == CursorLockMode.Locked;

    // Lopen: x = links/rechts, y = vooruit/achteruit
    public Vector2 Move
    {
        get
        {
            Vector2 v = Vector2.zero;
            Keyboard kb = Kb;
            if (kb != null)
            {
                if (kb.wKey.isPressed) v.y += 1;
                if (kb.sKey.isPressed) v.y -= 1;
                if (kb.dKey.isPressed) v.x += 1;
                if (kb.aKey.isPressed) v.x -= 1;
            }
            Gamepad pad = Pad;
            if (pad != null) v += ApplyDeadzone(pad.leftStick.ReadValue());
            return Vector2.ClampMagnitude(v, 1f);
        }
    }

    // Muisbeweging in pixels (alleen als de muis vastgezet is)
    public Vector2 MouseDelta => MouseActive ? Vector2.ClampMagnitude(Ms.delta.ReadValue(), 200f) : Vector2.zero;

    // Kijken met de rechter stick, in graden voor deze frame
    public Vector2 GamepadLook
    {
        get
        {
            Gamepad pad = Pad;
            if (pad == null) return Vector2.zero;
            Vector2 s = ApplyDeadzone(pad.rightStick.ReadValue());
            s *= s.magnitude; // kleine bewegingen extra precies
            return s * gamepadLookSpeed * GameSettings.PadSensitivity * Time.deltaTime;
        }
    }

    public bool JumpPressed => (Kb?.spaceKey.wasPressedThisFrame ?? false) || (Pad?.buttonSouth.wasPressedThisFrame ?? false);
    public bool SprintHeld => (Kb?.leftShiftKey.isPressed ?? false) || (Pad?.leftStickButton.isPressed ?? false);
    public bool FireHeld => (MouseActive && Ms.leftButton.isPressed) || (Pad?.rightTrigger.isPressed ?? false);
    public bool FirePressed => (MouseActive && Ms.leftButton.wasPressedThisFrame) || (Pad?.rightTrigger.wasPressedThisFrame ?? false);
    public bool AimHeld => (MouseActive && Ms.rightButton.isPressed) || (Pad?.leftTrigger.isPressed ?? false);
    public bool ReloadPressed => (Kb?.rKey.wasPressedThisFrame ?? false) || (Pad?.buttonWest.wasPressedThisFrame ?? false);
    public bool InteractHeld => (Kb?.eKey.isPressed ?? false) || (Pad?.buttonNorth.isPressed ?? false);
    public bool InteractPressed => (Kb?.eKey.wasPressedThisFrame ?? false) || (Pad?.buttonNorth.wasPressedThisFrame ?? false);

    // Mes: V of R3 (rechter stick indrukken)
    public bool MeleePressed => (Kb?.vKey.wasPressedThisFrame ?? false) || (Pad?.rightStickButton.wasPressedThisFrame ?? false);

    // Granaat: G of L1
    public bool GrenadePressed => (Kb?.gKey.wasPressedThisFrame ?? false) || (Pad?.leftShoulder.wasPressedThisFrame ?? false);

    // Scoreboard + grote kaart: Tab of Share ingedrukt houden
    public bool OverviewHeld => (Kb?.tabKey.isPressed ?? false) || (Pad?.selectButton.isPressed ?? false);

    // Pingen (iets aanwijzen voor je teamgenoot): F, middelste muisknop of D-pad omhoog
    public bool PingPressed => (Kb?.fKey.wasPressedThisFrame ?? false)
                               || (MouseActive && Ms.middleButton.wasPressedThisFrame)
                               || (Pad?.dpad.up.wasPressedThisFrame ?? false);

    // Wapen wisselen: Q, scrollwiel of R1
    public bool SwitchPressed => (Kb?.qKey.wasPressedThisFrame ?? false)
                                 || (MouseActive && Mathf.Abs(Ms.scroll.ReadValue().y) > 0.1f)
                                 || (Pad?.rightShoulder.wasPressedThisFrame ?? false);

    // Direct een wapen kiezen met 1 of 2 (geeft -1 als er niets gedrukt is)
    public int SlotPressed
    {
        get
        {
            Keyboard kb = Kb;
            if (kb == null) return -1;
            if (kb.digit1Key.wasPressedThisFrame) return 0;
            if (kb.digit2Key.wasPressedThisFrame) return 1;
            return -1;
        }
    }

    Vector2 ApplyDeadzone(Vector2 v)
    {
        float m = v.magnitude;
        if (m < stickDeadzone) return Vector2.zero;
        return v.normalized * Mathf.InverseLerp(stickDeadzone, 1f, Mathf.Min(m, 1f));
    }
}
