using UnityEngine;
using UnityEngine.InputSystem;

// Rondkijken met de muis en/of de rechter stick van de controller.
// Zet dit script op de Main Camera (die een kind is van Player).
// Escape opent het pauzemenu (zie GameManager). Klikken in het spel zet de muis weer vast.
public class MouseLook : MonoBehaviour
{
    public Transform playerBody;                   // sleep hier het Player-object in
    public float sensitivity = 0.1f;               // muisgevoeligheid
    public float aimSensitivityMultiplier = 0.5f;  // langzamer draaien tijdens richten
    public float maxLookAngle = 85f;

    private float pitch;
    private Gun gun;
    private PlayerMovement player;
    private PlayerInputSource input;
    private Vector3 baseLocalPosition;
    private float downBlend;                       // 0 = staan, 1 = neergeschoten

    private static int skipMouseFrames;            // muis even negeren na vastzetten

    void Start()
    {
        gun = GetComponent<Gun>();
        player = GetComponentInParent<PlayerMovement>();
        input = player != null ? player.Controls : GetComponentInParent<PlayerInputSource>();
        baseLocalPosition = transform.localPosition;
        pitch = 0f;
        transform.localRotation = Quaternion.identity;
    }

    void Update()
    {
        // Neergeschoten? Dan zakt de camera naar de grond en kantelt een beetje.
        bool down = player != null && player.IsDown;
        downBlend = Mathf.MoveTowards(downBlend, down ? 1f : 0f, Time.unscaledDeltaTime * 3f);
        transform.localPosition = baseLocalPosition + Vector3.down * 1.1f * downBlend;

        if (GameManager.InputBlocked || input == null)
        {
            ApplyRotation();
            return;
        }

        Vector2 mouse = Vector2.zero;
        if (input.UsesKeyboardMouse)
        {
            HandleCursor();
            if (skipMouseFrames > 0) skipMouseFrames--;
            else mouse = input.MouseDelta;
        }

        Vector2 delta = mouse * sensitivity * GameSettings.MouseSensitivity + input.GamepadLook;
        if (GameSettings.InvertY) delta.y = -delta.y;
        if (gun != null && gun.IsAiming) delta *= aimSensitivityMultiplier;

        pitch -= delta.y;
        pitch = Mathf.Clamp(pitch, -maxLookAngle, maxLookAngle);

        if (playerBody != null) playerBody.Rotate(Vector3.up * delta.x);

        ApplyRotation();
    }

    void ApplyRotation()
    {
        transform.localRotation = Quaternion.Euler(pitch, 0f, 20f * downBlend);
    }

    void HandleCursor()
    {
        Mouse mouse = Mouse.current;

        if (mouse != null && mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked)
        {
            LockCursor(true);
        }
    }

    public static void LockCursor(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
        if (locked) skipMouseFrames = 3;
    }
}
