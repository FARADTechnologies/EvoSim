using EvoSim.Core.Animals;
using UnityEngine;
using UnityEngine.InputSystem;

namespace EvoSim.Unity
{
    /// <summary>
    /// Free camera for watching the valley: WASD to move, Q/E down and up, hold the right
    /// mouse button to look, the wheel moves in and out, Shift goes faster; the lower it flies
    /// the slower it moves, so close views stay steady. It starts by following an animal. Tab
    /// follows the next one (G the next wolf), and there the wheel and the right mouse button
    /// zoom and circle around it; Esc returns to free flight. It stays above the terrain.
    /// </summary>
    public sealed class FlyCamera : MonoBehaviour
    {
        [SerializeField] SimulationHost host;
        [SerializeField] AnimalViews views;
        [SerializeField] Terrain terrain;
        [SerializeField] float speed = 60f;
        [SerializeField] float lookSensitivity = 0.12f;
        [SerializeField] float followDistance = 16f;

        float _yaw, _pitch, _dolly;
        int _followId;
        bool _started;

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

            if (!_started)
            {
                // The views appear a few frames after the simulation does.
                FollowNext(null);
                _started = _followId != 0 && views != null && views.TryGetPosition(_followId, out _);
                if (!_started) _followId = 0;
            }
            if (keyboard.tabKey.wasPressedThisFrame) FollowNext(null);
            if (keyboard.gKey.wasPressedThisFrame) FollowNext(Species.Wolf);
            if (keyboard.escapeKey.wasPressedThisFrame) _followId = 0;

            if (mouse.rightButton.isPressed)
            {
                var delta = mouse.delta.ReadValue();
                _yaw += delta.x * lookSensitivity;
                _pitch = Mathf.Clamp(_pitch - delta.y * lookSensitivity, -89f, 89f);
            }
            // One wheel step, whichever units the input settings report it in.
            float wheel = Mathf.Clamp(mouse.scroll.ReadValue().y, -1f, 1f);
            var rotation = Quaternion.Euler(_pitch, _yaw, 0f);

            if (_followId != 0 && views != null && views.TryGetPosition(_followId, out var target))
            {
                followDistance = Mathf.Clamp(followDistance * Mathf.Pow(0.85f, wheel), 3f, 200f);
                var wanted = target - rotation * Vector3.forward * followDistance + Vector3.up * (followDistance * 0.35f);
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
            float height = HeightAboveGround(transform.position);
            float pace = speed * Mathf.Clamp(height / 40f, 0.08f, 4f) * (keyboard.leftShiftKey.isPressed ? 4f : 1f);
            _dolly += wheel * Mathf.Max(height * 0.25f, 1.5f);
            float dolly = _dolly * (1f - Mathf.Exp(-8f * Time.unscaledDeltaTime));
            _dolly -= dolly;
            transform.rotation = rotation;
            transform.position = KeepAboveGround(transform.position + rotation * (move * pace * Time.unscaledDeltaTime + Vector3.forward * dolly));
        }

        float HeightAboveGround(Vector3 p) =>
            terrain == null ? p.y : p.y - terrain.SampleHeight(p) - terrain.transform.position.y;

        Vector3 KeepAboveGround(Vector3 p)
        {
            p.y += Mathf.Max(1.5f - HeightAboveGround(p), 0f);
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
