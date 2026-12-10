using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ProjectB.Visuals;
using UnityEngine;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Desktop shader precompile (ProjectBShaderPrecompile.jslib): the GPU program list captured by
    /// tools/webcheck/capture_shader_programs.py ships in StreamingAssets as gzip JSON that the jslib can read, every
    /// program references a vertex and a fragment source that exist, and the list is the size of a real capture.
    /// </summary>
    public class ShaderPrecompileTests
    {
        private const int VERTEX_SHADER = 35633;
        private const int FRAGMENT_SHADER = 35632;

        [Serializable]
        private class ProgramList
        {
            public int version;
            public string[] extensions;
            public string[] sources;
            public ProgramEntry[] programs;
        }

        [Serializable]
        private class ProgramEntry
        {
        }

        private static string ReadList()
        {
            string path = Path.Combine(Application.streamingAssetsPath, WebShaderPrecompile.STREAMING_ASSETS_FILE);
            Assert.IsTrue(File.Exists(path), "capture the list: tools/webcheck/capture_shader_programs.py <url>");

            byte[] bytes = File.ReadAllBytes(path);
            Assert.AreEqual(0x1f, bytes[0], "gzip magic: the jslib decompresses with DecompressionStream('gzip')");
            Assert.AreEqual(0x8b, bytes[1]);

            using (var input = new MemoryStream(bytes))
            using (var gzip = new GZipStream(input, CompressionMode.Decompress))
            using (var reader = new StreamReader(gzip, Encoding.UTF8))
            {
                return reader.ReadToEnd();
            }
        }

        [Test]
        public void ProgramList_DecompressesAndParses_WithSaneCounts()
        {
            ProgramList list = JsonUtility.FromJson<ProgramList>(ReadList());

            Assert.AreEqual(1, list.version);
            Assert.That(list.programs.Length, Is.InRange(40, 400), "a first run with LevelUp links about 90 programs");
            Assert.That(list.sources.Length, Is.InRange(list.programs.Length, list.programs.Length * 2));
            CollectionAssert.Contains(list.extensions, "KHR_parallel_shader_compile");
            foreach (string source in list.sources)
                StringAssert.StartsWith("#version 300 es", source);
        }

        [Test]
        public void EveryProgram_LinksOneVertexAndOneFragmentSourceFromTheList()
        {
            string json = ReadList();
            ProgramList list = JsonUtility.FromJson<ProgramList>(json);

            MatchCollection matches = Regex.Matches(json, @"""s"":\[\[(\d+),(\d+)\],\[(\d+),(\d+)\]\]");
            Assert.AreEqual(list.programs.Length, matches.Count, "each program lists exactly two shaders");

            foreach (Match match in matches)
            {
                Assert.AreEqual(VERTEX_SHADER, int.Parse(match.Groups[1].Value));
                Assert.AreEqual(FRAGMENT_SHADER, int.Parse(match.Groups[3].Value));
                Assert.Less(int.Parse(match.Groups[2].Value), list.sources.Length);
                Assert.Less(int.Parse(match.Groups[4].Value), list.sources.Length);
            }
        }
    }
}
