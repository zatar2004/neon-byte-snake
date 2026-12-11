using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NeonByte.EditorTools
{
    /// <summary>
    /// Project tooling: builds the game scene, configures the music import, renders offline snapshots
    /// of every screen and builds the Windows player. Every entry point also works from batch mode
    /// via -executeMethod.
    /// </summary>
    public static class NeonByteSetup
    {
        public const string ScenePath = "Assets/Scenes/NeonByte.unity";
        public const string MusicPath = "Assets/NeonByte/Resources/NeonByte/NeonDrive.ogg";

        [MenuItem("Neon Byte/Rebuild Game Scene")]
        public static void SetupScene()
        {
            AssetDatabase.ImportAsset(MusicPath, ImportAssetOptions.ForceUpdate);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 1f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color32(7, 6, 15, 255);
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 50f;
            camGo.transform.position = new Vector3(0f, 0f, -10f);
            camGo.AddComponent<AudioListener>();

            var game = new GameObject("NeonByte");
            game.AddComponent<NeonByteGame>();

            Directory.CreateDirectory("Assets/Scenes");
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new Exception("Could not save " + ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("[NeonByte] Scene written to " + ScenePath);
        }

        [MenuItem("Neon Byte/Build Windows Player")]
        public static void BuildWindows()
        {
            string path = Path.Combine(Directory.GetCurrentDirectory(), "Builds", "Windows", "NeonByte.exe");
            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = path,
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary sum = report.summary;
            Debug.Log("[NeonByte] Build " + sum.result + ": " + path + " (" + (sum.totalSize / (1024 * 1024)) + " MB, "
                      + sum.totalErrors + " errors, " + sum.totalWarnings + " warnings, " + sum.totalTime + ")");
            if (sum.result != BuildResult.Succeeded) throw new Exception("Build failed: " + sum.result);
        }

        // ------------------------------------------------------------------ offline snapshots

        [MenuItem("Neon Byte/Capture Offline Snapshots")]
        public static void CaptureMenu()
        {
            string dir = Path.Combine(Directory.GetCurrentDirectory(), "Snapshots");
            Capture(dir);
            EditorUtility.RevealInFinder(dir);
        }

        public static void CaptureCommandLine()
        {
            Capture(Path.Combine(Directory.GetCurrentDirectory(), "Snapshots"));
        }

        /// <summary>Batch-mode convenience: rebuild the scene, then render the snapshot tour.</summary>
        public static void SetupAndCaptureCommandLine()
        {
            SetupScene();
            CaptureCommandLine();
        }

        /// <summary>
        /// Plays a scripted tour of the game without a GPU (the whole game renders on the CPU) and saves PNGs.
        /// </summary>
        public static void Capture(string dir)
        {
            Directory.CreateDirectory(dir);
            var canvas = new PixelCanvas(GameCore.W, GameCore.H);
            var feed = new FakeAudioFeed();
            var settings = new GameSettings(false);
            var core = new GameCore(canvas, settings, feed, feed, feed, 12345);
            const float dt = 1f / 60f;

            Action<float> run = seconds =>
            {
                int frames = Mathf.Max(1, Mathf.RoundToInt(seconds / dt));
                for (int i = 0; i < frames; i++)
                {
                    feed.Update(dt);
                    core.Update(dt, InputState.None);
                }
                core.Render();
            };
            Action<InputState> press = s =>
            {
                feed.Update(dt);
                core.Update(dt, s);
                core.Render();
            };
            Action<string> shot = name => Save(canvas, Path.Combine(dir, name + ".png"), 2);

            run(2.5f); shot("01_title");
            press(new InputState { Any = true, Confirm = true });
            run(0.9f); shot("02_menu");
            press(new InputState { Down = true }); press(new InputState { Down = true });
            press(new InputState { Confirm = true });
            run(0.7f); shot("03_settings");
            press(new InputState { Back = true });
            run(0.6f);
            press(new InputState { Down = true });
            press(new InputState { Confirm = true });
            run(0.7f); shot("04_howto");
            press(new InputState { Back = true });
            run(0.6f);

            core.DebugAutopilot = true;
            core.DebugStartRun();
            run(0.6f); shot("05_countdown");
            run(8f); shot("06_play");
            SaveCrop(canvas, core.SnakeHead, Path.Combine(dir, "06b_head_closeup.png"), 120, 68, 6);
            core.DebugPlaceFruitAhead(FruitKind.Cherry);
            run(0.3f); shot("07_eat_a");
            run(0.1f); shot("07_eat_b");
            core.DebugShowLevelUp();
            run(0.45f); shot("08_levelup");
            run(20f); shot("09_play_later");
            SaveCrop(canvas, core.SnakeHead, Path.Combine(dir, "10_closeup.png"), 140, 80, 6);
            core.DebugPlaceFruitAhead(FruitKind.Virus);
            run(0.05f);
            SaveCrop(canvas, core.SnakeHead, Path.Combine(dir, "10b_virus_closeup.png"), 120, 68, 6);
            core.DebugPause();
            run(0.4f); shot("11_pause");
            press(new InputState { Pause = true });
            run(0.2f);
            core.DebugKill();
            run(0.05f); shot("12_death_flash");
            run(0.6f); shot("13_dissolve");
            run(1.4f); shot("14_gameover_in");
            run(1.2f); shot("15_gameover");
            Debug.Log("[NeonByte] Snapshots written to " + dir);
        }

        static void Save(PixelCanvas canvas, string path, int scale)
        {
            Color32[] px = canvas.ComposePreview(scale, 1.25f);
            WritePng(px, canvas.W * scale, canvas.H * scale, path);
        }

        static void SaveCrop(PixelCanvas canvas, Vector2 center, string path, int cw, int ch, int scale)
        {
            Color32[] full = canvas.ComposePreview(1, 1.25f);
            int x0 = Mathf.Clamp(Mathf.RoundToInt(center.x) - cw / 2, 0, canvas.W - cw);
            int y0 = Mathf.Clamp(Mathf.RoundToInt(center.y) - ch / 2, 0, canvas.H - ch);
            var outPx = new Color32[cw * scale * ch * scale];
            for (int y = 0; y < ch * scale; y++)
                for (int x = 0; x < cw * scale; x++)
                    outPx[y * cw * scale + x] = full[(y0 + y / scale) * canvas.W + x0 + x / scale];
            WritePng(outPx, cw * scale, ch * scale, path);
        }

        /// <summary>Writes top-down rows as a PNG (textures store rows bottom-up, so rows are flipped).</summary>
        static void WritePng(Color32[] topDown, int w, int h, string path)
        {
            var flipped = new Color32[topDown.Length];
            for (int y = 0; y < h; y++) Array.Copy(topDown, y * w, flipped, (h - 1 - y) * w, w);
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels32(flipped);
            tex.Apply(false);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }
    }
}
