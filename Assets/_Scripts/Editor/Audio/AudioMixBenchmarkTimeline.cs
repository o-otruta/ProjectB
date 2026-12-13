using System;
using System.Collections.Generic;
using System.IO;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Enemies;
using ProjectB.Player;
using UnityEngine;

namespace ProjectB.EditorScripts
{
    /// <summary>Records accepted audio voices and encounter state on the WAV's DSP timeline.</summary>
    internal sealed class AudioMixBenchmarkTimeline : IDisposable
    {
        private struct Row
        {
            public double time;
            public float runTime;
            public string kind;
            public string name;
            public string clip;
            public float gain;
            public float pitch;
            public int alive;
            public float target;
            public int heroHp;
            public int bossHp;
        }

        private readonly AudioManager audio;
        private readonly RunClock clock;
        private readonly List<Row> rows = new List<Row>(4096);
        private readonly double startTime = AudioSettings.dspTime;
        private double nextSampleTime;

        public AudioMixBenchmarkTimeline(AudioManager audio, RunClock clock)
        {
            this.audio = audio;
            this.clock = clock;
            if (audio != null) audio.BenchmarkVoicePlayed += OnVoicePlayed;
        }

        private Row NewRow(string kind, string name) => new Row
        {
            time = AudioSettings.dspTime - startTime,
            runTime = clock?.Seconds ?? 0f,
            kind = kind,
            name = name
        };

        private void OnVoicePlayed(SfxType type, AudioClip clip, float gain, float pitch)
        {
            Row row = NewRow("sfx", type.ToString());
            row.clip = clip.name;
            row.gain = gain;
            row.pitch = pitch;
            rows.Add(row);
        }

        public void Mark(string name) => rows.Add(NewRow("mark", name));

        public void Sample(EnemySpawner spawner, HeroHealth hero, EnemyBase boss)
        {
            if (AudioSettings.dspTime - startTime < nextSampleTime) return;

            Row row = NewRow("state", audio?.CurrentMusic.ToString());
            nextSampleTime = row.time + 0.25;
            row.gain = audio?.ActiveMusicSourceVolume ?? 0f;
            row.alive = spawner?.Registry.Count ?? 0;
            row.target = spawner?.Director.CurrentTargetAlive ?? 0f;
            row.heroHp = hero != null ? hero.CurrentHp : 0;
            row.bossHp = boss != null ? boss.CurrentHp : 0;
            rows.Add(row);
        }

        public void WriteAlongside(string wavPath)
        {
            using var writer = new StreamWriter(Path.ChangeExtension(wavPath, ".tsv"));
            writer.WriteLine("seconds\trun_seconds\tkind\tname\tclip\tgain\tpitch\talive\ttarget\thero_hp\tboss_hp");
            foreach (Row row in rows)
            {
                writer.WriteLine(FormattableString.Invariant(
                    $"{row.time:F3}\t{row.runTime:F3}\t{row.kind}\t{row.name}\t{row.clip}\t{row.gain:F4}\t{row.pitch:F4}\t{row.alive}\t{row.target:F1}\t{row.heroHp}\t{row.bossHp}"));
            }
        }

        public void Dispose()
        {
            if (audio != null) audio.BenchmarkVoicePlayed -= OnVoicePlayed;
        }
    }
}
