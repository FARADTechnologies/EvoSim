using System;
using System.IO;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace EvoSim.Unity.Editor
{
    /// <summary>
    /// Renders the open scene from any viewpoint without moving the main camera, for
    /// checking assets up close and for documentation images.
    /// </summary>
    public static class CaptureTools
    {
        [CliCommand("evosim_capture", "Render the scene from a point orbiting a target on the terrain (x, z in metres) and save a PNG. The main camera is copied, not moved.", Tags = new[] { "evosim" })]
        static object Capture(
            [CliArg("x", "Target east coordinate, metres from the terrain's south-west corner.", Required = true)] float x,
            [CliArg("z", "Target north coordinate, metres.", Required = true)] float z,
            [CliArg("distance", "Camera distance from the target, metres.", Required = true)] float distance,
            [CliArg("pitch", "Degrees the camera looks down.", Required = true)] float pitch,
            [CliArg("yaw", "Compass direction the camera looks towards, degrees (0 = north).", Required = true)] float yaw,
            [CliArg("path", "Output PNG, relative to the project folder.", Required = true)] string path,
            [CliArg("fov", "Vertical field of view, degrees.", Required = true)] float fov,
            [CliArg("width", "Image width, pixels.", Required = true)] int width,
            [CliArg("height", "Image height, pixels.", Required = true)] int height)
        {
            var terrain = Terrain.activeTerrain;
            var main = Camera.main;
            if (terrain == null || main == null) throw new InvalidOperationException("The open scene needs a terrain and a main camera.");

            var target = new Vector3(x, 0f, z);
            target.y = terrain.SampleHeight(target) + terrain.transform.position.y;
            var rotation = Quaternion.Euler(pitch, yaw, 0f);
            var position = target - rotation * Vector3.forward * distance;
            float ground = terrain.SampleHeight(position) + terrain.transform.position.y;
            position.y = Mathf.Max(position.y, ground + 1.7f);

            var go = UnityEngine.Object.Instantiate(main.gameObject);
            go.hideFlags = HideFlags.HideAndDontSave;
            var cam = go.GetComponent<Camera>();
            go.tag = "Untagged";
            cam.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position));
            cam.fieldOfView = fov;
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                cam.targetTexture = rt;
                cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
                // Terrain trees pick LODs and cross-fades per frame; render twice so the
                // second frame shows settled LODs.
                cam.Render();
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();
                string full = Path.GetFullPath(Path.Combine(Application.dataPath, "..", path));
                Directory.CreateDirectory(Path.GetDirectoryName(full));
                File.WriteAllBytes(full, tex.EncodeToPNG());
                return new { path, camera = new[] { position.x, position.y, position.z }, target = new[] { target.x, target.y, target.z } };
            }
            finally
            {
                RenderTexture.active = null;
                cam.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(tex);
                UnityEngine.Object.DestroyImmediate(rt);
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }
}
