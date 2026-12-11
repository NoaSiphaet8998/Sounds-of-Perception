using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// 簡易第一人稱控制：WASD 移動、滑鼠看、Shift 跑、Space 跳、Esc 放開滑鼠、左鍵重新鎖定。
/// 同時支援新版 Input System 與舊版 Input Manager。
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class SimpleFirstPersonController : MonoBehaviour
{
    public Transform cameraTransform;
    public float walkSpeed = 1.6f;      // 一般步行約 1.4–1.6 m/s
    public float runSpeed = 4.5f;
    public float jumpHeight = 0.8f;
    public float gravity = -18f;
    [Tooltip("新版 Input System：每像素轉幾度")]
    public float mouseSensitivity = 0.1f;
    [Tooltip("舊版 Input Manager 的倍率")]
    public float legacyMouseSensitivity = 2f;

    CharacterController cc;
    float pitch;
    float verticalVelocity;

    void Start()
    {
        cc = GetComponent<CharacterController>();
        if (cameraTransform == null)
        {
            var cam = GetComponentInChildren<Camera>();
            if (cam != null) cameraTransform = cam.transform;
        }
        LockCursor(true);
    }

    void LockCursor(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    void Update()
    {
        Vector2 move = Vector2.zero;
        Vector2 look = Vector2.zero;
        bool run = false, jump = false, esc = false, click = false;

#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        var ms = Mouse.current;
        if (kb != null)
        {
            if (kb.wKey.isPressed) move.y += 1f;
            if (kb.sKey.isPressed) move.y -= 1f;
            if (kb.dKey.isPressed) move.x += 1f;
            if (kb.aKey.isPressed) move.x -= 1f;
            run = kb.leftShiftKey.isPressed;
            jump = kb.spaceKey.wasPressedThisFrame;
            esc = kb.escapeKey.wasPressedThisFrame;
        }
        if (ms != null)
        {
            look = ms.delta.ReadValue() * mouseSensitivity;
            click = ms.leftButton.wasPressedThisFrame;
        }
#else
        move = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
        look = new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) * legacyMouseSensitivity;
        run = Input.GetKey(KeyCode.LeftShift);
        jump = Input.GetKeyDown(KeyCode.Space);
        esc = Input.GetKeyDown(KeyCode.Escape);
        click = Input.GetMouseButtonDown(0);
#endif

        if (esc) LockCursor(false);
        if (click) LockCursor(true);

        if (Cursor.lockState == CursorLockMode.Locked && cameraTransform != null)
        {
            transform.Rotate(0f, look.x, 0f);
            pitch = Mathf.Clamp(pitch - look.y, -85f, 85f);
            cameraTransform.localEulerAngles = new Vector3(pitch, 0f, 0f);
        }

        move = Vector2.ClampMagnitude(move, 1f);
        Vector3 dir = transform.right * move.x + transform.forward * move.y;
        float speed = run ? runSpeed : walkSpeed;

        if (cc.isGrounded && verticalVelocity < 0f) verticalVelocity = -2f;
        if (cc.isGrounded && jump) verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
        verticalVelocity += gravity * Time.deltaTime;

        cc.Move((dir * speed + Vector3.up * verticalVelocity) * Time.deltaTime);
    }
}
