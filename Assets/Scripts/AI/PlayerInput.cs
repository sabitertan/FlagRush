using UnityEngine;

namespace FlagRush
{
    /// <summary>
    /// Keyboard + mouse: WASD move, mouse look, Shift sprint, Space jump, Q / Left Ctrl dash,
    /// Left Click fire, Right Click aim, R reload, 1-5 or wheel to switch weapons, E enter/exit vehicles
    /// (in a vehicle: W/S throttle, A/D steer, mouse aims the turret).
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class PlayerInput : MonoBehaviour
    {
        public static float Sensitivity = 2f;
        public Vector2 LookDelta { get; private set; }

        Soldier s;

        void Awake() => s = GetComponent<Soldier>();

        static float K(KeyCode k) => Input.GetKey(k) ? 1f : 0f;

        void Update()
        {
            var gm = GameManager.I;
            LookDelta = Vector2.zero;
            if (s == null || !s.Alive || gm == null) return;
            bool live = gm.State == GState.Playing || gm.State == GState.Countdown;
            if (!live || Cursor.lockState != CursorLockMode.Locked) { s.SetInput(SoldierInput.None); return; }

            float mx = Input.GetAxisRaw("Mouse X"), my = Input.GetAxisRaw("Mouse Y");
            float sens = Sensitivity * (s.Aiming ? s.Current.def.aimFov / 75f : 1f);
            s.Yaw += mx * sens;
            s.Pitch = Mathf.Clamp(s.Pitch - my * sens, -85f, 85f);
            LookDelta = new Vector2(mx, my);

            Vector3 local = new Vector3(K(KeyCode.D) - K(KeyCode.A), 0f, K(KeyCode.W) - K(KeyCode.S));
            Vector3 move = Quaternion.Euler(0f, s.Yaw, 0f) * Vector3.ClampMagnitude(local, 1f);

            var inp = SoldierInput.None;
            inp.move = move;
            inp.sprint = Input.GetKey(KeyCode.LeftShift);
            inp.jump = Input.GetKeyDown(KeyCode.Space);
            inp.dash = Input.GetKeyDown(KeyCode.Q) || Input.GetKeyDown(KeyCode.LeftControl);
            inp.fire = Input.GetMouseButton(0);
            inp.firePressed = Input.GetMouseButtonDown(0);
            inp.aim = Input.GetMouseButton(1);
            inp.reload = Input.GetKeyDown(KeyCode.R);
            inp.use = Input.GetKeyDown(KeyCode.E);
            inp.drive = new Vector2(local.x, local.z);
            inp.lift = (Input.GetKey(KeyCode.Space) ? 1f : 0f) - (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.C) ? 1f : 0f);
            if (Input.GetKeyDown(KeyCode.Alpha1)) inp.switchTo = 0;
            if (Input.GetKeyDown(KeyCode.Alpha2)) inp.switchTo = 1;
            if (Input.GetKeyDown(KeyCode.Alpha3)) inp.switchTo = 2;
            if (Input.GetKeyDown(KeyCode.Alpha4)) inp.switchTo = 3;
            if (Input.GetKeyDown(KeyCode.Alpha5)) inp.switchTo = 4;
            float wheel = Input.GetAxisRaw("Mouse ScrollWheel");
            if (wheel > 0.01f) inp.cycle = -1;
            else if (wheel < -0.01f) inp.cycle = 1;
            if (gm.State == GState.Countdown) { inp.fire = inp.firePressed = inp.use = false; inp.move = Vector3.zero; inp.drive = Vector2.zero; }
            s.SetInput(inp);
        }
    }
}
