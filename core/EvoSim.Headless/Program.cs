using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using EvoSim.Core;
using EvoSim.Core.Animals;
using EvoSim.Core.Environment;

// Runs the simulation without rendering and prints a population summary.
//
//   dotnet run --project core/EvoSim.Headless -- --seed 42 --hours 2 --terrain unity/Assets/EvoSim/Terrain/LamarValley
//
// Without --terrain a flat 5 km map with uniform forage and water everywhere is used; with
// it, the forage map (forage.bytes + forage.json) and the water map (water.bytes +
// water.json) in the same folder are loaded when present.

// Same number formatting on every machine, so logs from different runs compare.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

var options = ParseArgs(args);
ulong seed = ulong.Parse(options.GetValueOrDefault("seed", "1"), CultureInfo.InvariantCulture);
double hours = double.Parse(options.GetValueOrDefault("hours", "1"), CultureInfo.InvariantCulture);
var config = new SimConfig
{
    Seed = seed,
    InitialElk = int.Parse(options.GetValueOrDefault("elk", "60"), CultureInfo.InvariantCulture),
    InitialWolves = int.Parse(options.GetValueOrDefault("wolves", "6"), CultureInfo.InvariantCulture),
};

bool hasTerrain = options.TryGetValue("terrain", out var dir);
var terrain = hasTerrain ? LoadTerrain(dir) : HeightField.Flat(5000f, 2000f);
var world = new World(config, terrain, hasTerrain ? LoadForage(dir) : null, hasTerrain ? LoadWater(dir) : null);
world.Populate();

long ticks = (long)Math.Round(hours * 3600 / config.TickSeconds);
long reportEvery = (long)Math.Round(600 / config.TickSeconds);
var clock = Stopwatch.StartNew();

Console.WriteLine($"seed {seed}, terrain {terrain.SizeMeters / 1000:0.#} km, {hours} simulated hours ({ticks:N0} ticks)");
Console.WriteLine("sim time   elk  wolves  forage t");
for (long t = 0; t < ticks; t++)
{
    world.Step();
    if ((t + 1) % reportEvery == 0)
        Console.WriteLine($"{TimeSpan.FromSeconds(world.TimeSeconds),9:hh\\:mm}  {world.Animals.CountAlive(Species.Elk),4}  {world.Animals.CountAlive(Species.Wolf),6}  {world.Forage.TotalKilograms() / 1000,8:0.0}");
}
clock.Stop();
Console.WriteLine($"state hash {world.ComputeStateHash():x16}");
Console.WriteLine($"{ticks / clock.Elapsed.TotalSeconds:N0} ticks/s ({world.TimeSeconds / clock.Elapsed.TotalSeconds:N0}x real time)");

static HeightField LoadTerrain(string directory)
{
    using var meta = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "terrain.json")));
    var root = meta.RootElement;
    return HeightField.FromR16(
        File.ReadAllBytes(Path.Combine(directory, "height.r16")),
        root.GetProperty("resolution").GetInt32(),
        root.GetProperty("sizeMeters").GetSingle(),
        root.GetProperty("minHeight").GetSingle(),
        root.GetProperty("maxHeight").GetSingle());
}

static ForageField LoadForage(string directory)
{
    string metaPath = Path.Combine(directory, "forage.json");
    if (!File.Exists(metaPath)) return null;
    using var meta = JsonDocument.Parse(File.ReadAllText(metaPath));
    var root = meta.RootElement;
    return ForageField.FromR16(
        File.ReadAllBytes(Path.Combine(directory, "forage.bytes")),
        root.GetProperty("resolution").GetInt32(),
        root.GetProperty("sizeMeters").GetSingle(),
        root.GetProperty("gramsPerUnit").GetSingle());
}

static WaterField LoadWater(string directory)
{
    string metaPath = Path.Combine(directory, "water.json");
    if (!File.Exists(metaPath)) return null;
    using var meta = JsonDocument.Parse(File.ReadAllText(metaPath));
    var root = meta.RootElement;
    return WaterField.FromR16(
        File.ReadAllBytes(Path.Combine(directory, "water.bytes")),
        root.GetProperty("resolution").GetInt32(),
        root.GetProperty("sizeMeters").GetSingle(),
        root.GetProperty("metresPerUnit").GetSingle());
}

static Dictionary<string, string> ParseArgs(string[] args)
{
    var result = new Dictionary<string, string>();
    for (int i = 0; i < args.Length - 1; i++)
        if (args[i].StartsWith("--")) result[args[i][2..]] = args[i + 1];
    return result;
}
