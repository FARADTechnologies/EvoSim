using EvoSim.Core.Animals;
using UnityEngine;
using UnityEngine.InputSystem;

namespace EvoSim.Unity
{
    /// <summary>
    /// Free camera for watching the valley: WASD to move, Q/E down and up, hold the right
    /// mouse button to look, the wheel changes speed, Shift goes faster. Tab follows the next
    /// animal (G the next wolf), Esc returns to free flight. It stays above the terrain.
    /// </summary>
    public sealed class FlyCamera : MonoBehaviour
    {
        [SerializeField] SimulationHost host;
        [SerializeField] AnimalViews views;
        [SerializeField] Terrain terrain;
        [SerializeField] float speed = 60f;
        [SerializeField] float lookSensitivity = 0.12f;
        [SerializeField] float followDistance = 16f;
        [SerializeField] float followHeight = 6f;

        float _yaw, _pitch;
        int _followId;

        /// <summary>Id of the animal being followed, or 0.</summary>
        public int FollowId => _followId;

        public void Configure(SimulationHost simulation, AnimalViews animalViews, Terrain ground)
        {
            host = simulation;
            views = animalViews;
            terrain = ground;
        }

        void OnEnable()
        {
            var e = transform.eulerAngles;
            _yaw = e.y;
            _pitch = e.x > 180f ? e.x - 360f : e.x;
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            if (keyboard == null || mouse == null) return;

            if (keyboard.tabKey.wasPressedThisFrame) FollowNext(null);
            if (keyboard.gKey.wasPressedThisFrame) FollowNext(Species.Wolf);
            if (keyboard.escapeKey.wasPressedThisFrame) _followId = 0;

            if (mouse.rightButton.isPressed)
            {
                var delta = mouse.delta.ReadValue();
                _yaw += delta.x * lookSensitivity;
                _pitch = Mathf.Clamp(_pitch - delta.y * lookSensitivity, -89f, 89f);
            }
            speed = Mathf.Clamp(speed * Mathf.Pow(1.15f, mouse.scroll.ReadValue().y * 0.01f), 2f, 800f);
            var rotation = Quaternion.Euler(_pitch, _yaw, 0f);

            if (_followId != 0 && views != null && views.TryGetPosition(_followId, out var target))
            {
                var wanted = target - rotation * Vector3.forward * followDistance + Vector3.up * followHeight;
                transform.position = Vector3.Lerp(transform.position, KeepAboveGround(wanted), 1f - Mathf.Exp(-4f * Time.unscaledDeltaTime));
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(target + Vector3.up - transform.position), 1f - Mathf.Exp(-6f * Time.unscaledDeltaTime));
                return;
            }
            _followId = 0;

            var move = Vector3.zero;
            if (keyboard.wKey.isPressed) move += Vector3.forward;
            if (keyboard.sKey.isPressed) move += Vector3.back;
            if (keyboard.dKey.isPressed) move += Vector3.right;
            if (keyboard.aKey.isPressed) move += Vector3.left;
            if (keyboard.eKey.isPressed) move += Vector3.up;
            if (keyboard.qKey.isPressed) move += Vector3.down;
            float boost = keyboard.leftShiftKey.isPressed ? 4f : 1f;
            transform.rotation = rotation;
            transform.position = KeepAboveGround(transform.position + rotation * move * speed * boost * Time.unscaledDeltaTime);
        }

        Vector3 KeepAboveGround(Vector3 p)
        {
            if (terrain == null) return p;
            float ground = terrain.SampleHeight(p) + terrain.transform.position.y;
            p.y = Mathf.Max(p.y, ground + 1.5f);
            return p;
        }

        void FollowNext(Species? only)
        {
            if (host == null || host.World == null) return;
            var a = host.World.Animals;
            int start = a.IndexOf(_followId);
            for (int step = 1; step <= a.Count; step++)
            {
                int i = (start + step + a.Count) % Mathf.Max(a.Count, 1);
                if (i < 0 || i >= a.Count || !a.IsAlive(i)) continue;
                if (only.HasValue && a.Species[i] != only.Value) continue;
                _followId = a.Id[i];
                return;
            }
        }
    }
}
