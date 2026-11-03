using System;
using System.Text;
using EvoSim.Core;
using EvoSim.Core.Animals;
using EvoSim.Core.Genetics;
using UnityEngine;
using UnityEngine.UIElements;

namespace EvoSim.Unity
{
    /// <summary>
    /// On-screen panel built with UI Toolkit: simulation time and speed controls,
    /// populations, births and deaths, standing forage, and the needs and genes of the
    /// animal the camera follows. It only reads the core, except for the time scale.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class SimulationHud : MonoBehaviour
    {
        [SerializeField] SimulationHost host;
        [SerializeField] FlyCamera flyCamera;

        static readonly Color TextColour = new Color(0.93f, 0.95f, 0.9f);
        static readonly float[] Speeds = { 0f, 1f, 10f, 60f, 200f };
        static readonly string[] SpeedLabels = { "Pause", "1x", "10x", "60x", "200x" };

        Label _time, _populations, _events, _forage, _animal, _help;
        VisualElement _animalPanel;
        readonly Button[] _speedButtons = new Button[Speeds.Length];
        float _nextRefresh;

        public void Configure(SimulationHost simulation, FlyCamera camera)
        {
            host = simulation;
            flyCamera = camera;
        }

        void OnEnable()
        {
            var root = GetComponent<UIDocument>().rootVisualElement;
            root.Clear();
            root.style.position = Position.Absolute;
            root.style.left = root.style.top = root.style.right = root.style.bottom = 0;
            root.pickingMode = PickingMode.Ignore;

            var panel = Panel(root, 12f, 12f, 300f);
            var title = new Label("EvoSim: Lamar Valley");
            title.style.fontSize = 16;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.marginBottom = 4;
            title.style.color = TextColour;
            panel.Add(title);
            _time = AddLine(panel);

            var speeds = new VisualElement();
            speeds.style.flexDirection = FlexDirection.Row;
            speeds.style.marginTop = 4;
            speeds.style.marginBottom = 6;
            for (int k = 0; k < Speeds.Length; k++)
            {
                float value = Speeds[k];
                var b = new Button(() => { if (host != null) host.TimeScale = value; }) { text = SpeedLabels[k] };
                b.style.flexGrow = 1;
                b.style.marginLeft = b.style.marginRight = 1;
                b.style.color = TextColour;
                _speedButtons[k] = b;
                speeds.Add(b);
            }
            panel.Add(speeds);

            _populations = AddLine(panel);
            _events = AddLine(panel);
            _forage = AddLine(panel);
            _help = AddLine(panel);
            _help.text = "Click the view first. WASD move, Q/E down/up, right mouse look, wheel zoom, Shift faster\nTab follow next animal, G next wolf, Esc free flight";
            _help.style.fontSize = 11;
            _help.style.marginTop = 6;
            _help.style.opacity = 0.75f;

            _animalPanel = Panel(root, 12f, 250f, 300f);
            _animal = AddLine(_animalPanel);
        }

        static VisualElement Panel(VisualElement root, float left, float top, float width)
        {
            var p = new VisualElement();
            p.style.position = Position.Absolute;
            p.style.left = left;
            p.style.top = top;
            p.style.width = width;
            p.style.paddingLeft = p.style.paddingRight = 10;
            p.style.paddingTop = p.style.paddingBottom = 8;
            p.style.backgroundColor = new Color(0.05f, 0.07f, 0.06f, 0.78f);
            p.style.borderTopLeftRadius = p.style.borderTopRightRadius = p.style.borderBottomLeftRadius = p.style.borderBottomRightRadius = 6;
            root.Add(p);
            return p;
        }

        static Label AddLine(VisualElement parent)
        {
            var l = new Label();
            l.style.color = TextColour;
            l.style.fontSize = 13;
            l.style.whiteSpace = WhiteSpace.Normal;
            parent.Add(l);
            return l;
        }

        void Update()
        {
            if (host == null || host.World == null || _time == null) return;
            if (Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + 0.25f;
            var world = host.World;

            var t = TimeSpan.FromSeconds(world.TimeSeconds);
            _time.text = $"Day {(int)t.TotalDays + 1}, {t.Hours:00}:{t.Minutes:00}   ·   {Mathf.RoundToInt(1f / Mathf.Max(Time.smoothDeltaTime, 1e-4f))} FPS";
            for (int k = 0; k < Speeds.Length; k++)
                _speedButtons[k].style.backgroundColor = Mathf.Approximately(host.TimeScale, Speeds[k])
                    ? new Color(0.25f, 0.5f, 0.3f) : new Color(0.2f, 0.22f, 0.2f);

            int elk = world.Animals.CountAlive(Species.Elk), wolves = world.Animals.CountAlive(Species.Wolf);
            _populations.text = $"Elk {elk}     Wolves {wolves}";
            long ElkDeaths(DeathCause c) => world.Deaths[0, (int)c];
            long WolfDeaths(DeathCause c) => world.Deaths[1, (int)c];
            _events.text = $"Born: elk {world.Births[0]}, wolf {world.Births[1]}     Kills: {world.Kills}\n" +
                           $"Elk deaths: hunger {ElkDeaths(DeathCause.Starvation)}, thirst {ElkDeaths(DeathCause.Thirst)}, age {ElkDeaths(DeathCause.OldAge)}\n" +
                           $"Wolf deaths: hunger {WolfDeaths(DeathCause.Starvation)}, thirst {WolfDeaths(DeathCause.Thirst)}, age {WolfDeaths(DeathCause.OldAge)}, kicks {WolfDeaths(DeathCause.Injury)}";
            _forage.text = $"Forage {world.Forage.TotalKilograms() / 1000.0:0} t     Carcass meat {world.Carcasses.TotalMeatKg():0} kg";

            ShowAnimal(world);
        }

        void ShowAnimal(World world)
        {
            var a = world.Animals;
            int i = flyCamera != null ? a.IndexOf(flyCamera.FollowId) : -1;
            bool show = i >= 0 && a.IsAlive(i);
            _animalPanel.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show) return;

            var g = a.Genome[i];
            var text = new StringBuilder();
            text.Append($"{a.Sex[i]} {a.Species[i]} #{a.Id[i]}, generation {a.Generation[i]}\n");
            text.Append($"{a.AgeSeconds[i] / Core.Systems.AgingSystem.SecondsPerYear:0.0} years, {a.MassKg[i]:0} kg{(a.IsPregnant(i) ? ", pregnant" : "")}\n");
            text.Append($"Doing: {a.Intent[i].Activity}, {a.Velocity[i].Length():0.0} m/s\n");
            text.Append($"Energy {100f * a.EnergyJoules[i] / Mathf.Max(a.EnergyCapacity[i], 1f):0}%   Water {100f * a.WaterLitres[i] / Mathf.Max(a.WaterCapacity[i], 0.01f):0}%   Fatigue {100f * a.Fatigue[i]:0}%\n");
            text.Append("Genes:");
            for (int k = 0; k < Genome.GeneCount; k++)
                text.Append($" {Genome.Name(k)} {g[k]:0.00}");
            _animal.text = text.ToString();
        }
    }
}
