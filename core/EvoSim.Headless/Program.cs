using Activity = EvoSim.Core.Brains.Activity;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using EvoSim.Core;
using EvoSim.Core.Animals;
using EvoSim.Core.Brains;
using EvoSim.Core.Environment;
using EvoSim.Core.Genetics;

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
double reportMinutes = double.Parse(options.GetValueOrDefault("report", "10"), CultureInfo.InvariantCulture);
var config = new SimConfig
{
    Seed = seed,
    InitialElk = int.Parse(options.GetValueOrDefault("elk", "60"), CultureInfo.InvariantCulture),
    InitialWolves = int.Parse(options.GetValueOrDefault("wolves", "6"), CultureInfo.InvariantCulture),
};
// A longer tick runs long experiments faster; 0.2 s still resolves a chase to under 3 m.
if (options.TryGetValue("tick", out var tick))
    config.TickSeconds = float.Parse(tick, CultureInfo.InvariantCulture);
if (options.TryGetValue("speedup", out var speedup))
    config.LifeHistorySpeedup = float.Parse(speedup, CultureInfo.InvariantCulture);

bool hasTerrain = options.TryGetValue("terrain", out var dir);
var terrain = hasTerrain ? LoadTerrain(dir) : HeightField.Flat(5000f, 2000f);
var world = new World(config, terrain, hasTerrain ? LoadForage(dir) : null, hasTerrain ? LoadWater(dir) : null);
world.Populate();
if (options.ContainsKey("trace-deaths"))
{
    world.AnimalDying += (i, cause) =>
    {
        var a = world.Animals;
        var pos = a.Position[i];
        Console.WriteLine($"DEATH t={world.TimeSeconds / 86400:0.000}d {a.Species[i]} #{a.Id[i]} {cause} at ({pos.X:0},{pos.Y:0}) waterDist={world.Water.DistanceAt(pos):0.0} slope={world.Terrain.SlopeDegrees(pos):0} " +
                          $"activity={a.Intent[i].Activity} pace={a.Intent[i].Pace:0.00} speed={a.Velocity[i].Length():0.00} energy={a.EnergyJoules[i] / Math.Max(a.EnergyCapacity[i], 1f):0.00} water={a.WaterLitres[i] / Math.Max(a.WaterCapacity[i], 0.01f):0.00} fatigue={a.Fatigue[i]:0.00} mass={a.MassKg[i]:0} ageY={a.AgeSeconds[i] / 31557600f:0.0}");
    };
}

long ticks = (long)Math.Round(hours * 3600 / config.TickSeconds);
long reportEvery = Math.Max(1, (long)Math.Round(reportMinutes * 60 / config.TickSeconds));
var clock = Stopwatch.StartNew();

Console.WriteLine($"seed {seed}, terrain {terrain.SizeMeters / 1000:0.#} km, {hours} simulated hours ({ticks:N0} ticks), life history x{config.LifeHistorySpeedup}");
Console.WriteLine(" day hh:mm    elk (young)  wolves (young)  births e/w  kills  forage t  carcass kg  elk activity");
for (long t = 0; t < ticks; t++)
{
    world.Step();
    if ((t + 1) % reportEvery == 0) Console.WriteLine(Report(world));
}
clock.Stop();
Console.WriteLine();
Console.WriteLine(Summary(world));
Console.WriteLine($"state hash {world.ComputeStateHash():x16}");
Console.WriteLine($"{ticks / clock.Elapsed.TotalSeconds:N0} ticks/s ({world.TimeSeconds / clock.Elapsed.TotalSeconds:N0}x real time)");

static string Report(World world)
{
    var a = world.Animals;
    int elk = 0, elkYoung = 0, wolves = 0, wolfYoung = 0;
    var activities = new int[11];
    for (int i = 0; i < a.Count; i++)
    {
        if (!a.IsAlive(i)) continue;
        bool young = !world.IsAdult(i);
        if (a.Species[i] == Species.Elk)
        {
            elk++;
            if (young) elkYoung++;
            activities[(int)a.Intent[i].Activity]++;
        }
        else
        {
            wolves++;
            if (young) wolfYoung++;
        }
    }
    var time = TimeSpan.FromSeconds(world.TimeSeconds);
    string Share(Activity act) => elk == 0 ? "0" : $"{100 * activities[(int)act] / elk}";
    return $"{(int)time.TotalDays,4} {time:hh\\:mm}  {elk,5} ({elkYoung,4})  {wolves,6} ({wolfYoung,4})  {world.Births[0],5}/{world.Births[1],-4}  {world.Kills,5}  {world.Forage.TotalKilograms() / 1000,8:0.0}  {world.Carcasses.TotalMeatKg(),10:0}  " +
           $"graze {Share(Activity.Graze)}% drink {Share(Activity.Drink)}% rest {Share(Activity.Rest)}% flee {Share(Activity.Flee)}% mate {Share(Activity.Mate)}%";
}

static string Summary(World world)
{
    var a = world.Animals;
    var lines = new List<string>();
    foreach (var species in new[] { Species.Elk, Species.Wolf })
    {
        int s = (int)species;
        var causes = string.Join(", ", Enum.GetValues(typeof(DeathCause)).Cast<DeathCause>().Where(c => c != DeathCause.None)
            .Select(c => $"{c.ToString().ToLowerInvariant()} {world.Deaths[s, (int)c]}"));
        lines.Add($"{species}: {a.CountAlive(species)} alive, {world.Births[s]} born; deaths: {causes}");
        var genes = new double[Genome.GeneCount];
        int n = 0, maxGeneration = 0;
        for (int i = 0; i < a.Count; i++)
        {
            if (!a.IsAlive(i) || a.Species[i] != species) continue;
            n++;
            maxGeneration = Math.Max(maxGeneration, a.Generation[i]);
            for (int k = 0; k < Genome.GeneCount; k++) genes[k] += a.Genome[i][k];
        }
        if (n > 0)
            lines.Add("  mean genes: " + string.Join("  ", Enumerable.Range(0, Genome.GeneCount).Select(k => $"{Genome.Name(k)} {genes[k] / n:0.000}")) + $"; latest generation {maxGeneration}");
    }
    lines.Add($"kills {world.Kills}, conceptions {world.Conceptions}");
    return string.Join(Environment.NewLine, lines);
}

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
