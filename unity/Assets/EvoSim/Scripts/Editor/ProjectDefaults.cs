using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEngine.Rendering;

namespace EvoSim.Unity.Editor
{
    /// <summary>Project-wide player settings EvoSim relies on, applied in one place.</summary>
    public static class ProjectDefaults
    {
        [CliCommand("evosim_apply_project_defaults", "Apply EvoSim's project-wide player settings: Direct3D 11 first on Windows, run in background.", Tags = new[] { "evosim" })]
        static object Apply()
        {
            // Direct3D 12 hit an unrecoverable device error on the development laptop's
            // RTX 3050 during asset import; Direct3D 11 is the stable default, with 12 kept
            // as a fallback.
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64,
                new[] { GraphicsDeviceType.Direct3D11, GraphicsDeviceType.Direct3D12 });

            // The simulation must keep running when the window loses focus.
            PlayerSettings.runInBackground = true;

            AssetDatabase.SaveAssets();
            return new
            {
                windowsGraphicsApis = string.Join(",", PlayerSettings.GetGraphicsAPIs(BuildTarget.StandaloneWindows64)),
                runInBackground = PlayerSettings.runInBackground,
            };
        }
    }
}
