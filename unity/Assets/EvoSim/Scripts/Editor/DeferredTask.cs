using System;
using System.Collections.Generic;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEngine;

namespace EvoSim.Unity.Editor
{
    /// <summary>
    /// Runs long editor work (asset imports, terrain and vegetation builds) on a later
    /// editor tick so a CLI command can return at once instead of exceeding the pipeline
    /// server's main-thread time limit. Poll the result with evosim_task_status.
    /// </summary>
    public static class DeferredTask
    {
        sealed class Entry
        {
            public string State = "queued";
            public object Result;
            public string Error;
            public DateTime Started;
            public double Seconds;
        }

        static readonly Dictionary<string, Entry> Tasks = new Dictionary<string, Entry>();

        public static object Run(string name, Func<object> work)
        {
            var entry = new Entry();
            Tasks[name] = entry;
            EditorApplication.delayCall += () =>
            {
                entry.State = "running";
                entry.Started = DateTime.UtcNow;
                try
                {
                    entry.Result = work();
                    entry.State = "completed";
                }
                catch (Exception e)
                {
                    entry.State = "failed";
                    entry.Error = e.ToString();
                    Debug.LogException(e);
                }
                entry.Seconds = (DateTime.UtcNow - entry.Started).TotalSeconds;
            };
            return new { task = name, state = entry.State, poll = $"unity command evosim_task_status --name {name}" };
        }

        [CliCommand("evosim_task_status", "State and result of a deferred EvoSim editor task (queued, running, completed, failed).", Tags = new[] { "evosim" })]
        static object Status([CliArg("name", "Task name returned by the command that started it.", Required = true)] string name)
        {
            if (!Tasks.TryGetValue(name, out var e))
                return new { task = name, state = "unknown", note = "No such task since the last domain reload." };
            return new { task = name, state = e.State, seconds = e.Seconds, result = e.Result, error = e.Error };
        }
    }
}
