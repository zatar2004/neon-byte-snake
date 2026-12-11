using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace NeonByte
{
    /// <summary>
    /// Unity host for NEON BYTE: owns the pixel canvas, shows it on a full-screen quad through the CRT shader,
    /// and feeds the game core with input, time and audio.
    /// Run the player with "-nbshots &lt;folder&gt;" to capture a scripted screenshot tour and quit.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NeonByteGame : MonoBehaviour
    {
        public const int CanvasW = GameCore.W, CanvasH = GameCore.H;

        PixelCanvas canvas;
        GameCore core;
        GameSettings settings;
        AudioDirector audioDirector;
        GameInput input;
        Camera cam;
        Material material;
        Transform screen;
        Mesh quadMesh;
        Rect quadPixels;
        bool usingCrtShader;
        bool scripted;
        InputState injected;
        bool hasInjected;
        readonly System.Diagnostics.Stopwatch frameWatch = new System.Diagnostics.Stopwatch();
        float avgFrameMs, peakFrameMs;
        UiState lastState;

        static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        static readonly int GlowTexId = Shader.PropertyToID("_GlowTex");
        static readonly int ScanlineId = Shader.PropertyToID("_Scanline");
        static readonly int VignetteId = Shader.PropertyToID("_Vignette");
        static readonly int CurvatureId = Shader.PropertyToID("_Curvature");
        static readonly int ChromaId = Shader.PropertyToID("_Chroma");
        static readonly int GlowStrengthId = Shader.PropertyToID("_GlowStrength");
        static readonly int PixelScaleId = Shader.PropertyToID("_PixelScale");
        static readonly int CanvasSizeId = Shader.PropertyToID("_CanvasSize");

        void Awake()
        {
            QualitySettings.vSyncCount = 1;
            Application.targetFrameRate = 60;
            settings = new GameSettings(true);
            canvas = new PixelCanvas(CanvasW, CanvasH);
            audioDirector = new AudioDirector(transform)
            {
                MusicVolume = settings.Music,
                SfxVolume = settings.Sfx
            };
            input = new GameInput();
            core = new GameCore(canvas, settings, audioDirector, audioDirector, audioDirector, Environment.TickCount);
            SetupDisplay();

            // Near-silent (-46 dB) rather than 0: a fully muted listener lets the audio engine
            // virtualize the music voice, which stops the spectrum analysis the visuals use.
            if (HasArg("-nbmute")) AudioListener.volume = 0.005f;
            string shots = GetArg("-nbshots");
            if (!string.IsNullOrEmpty(shots))
            {
                Application.runInBackground = true;
                StartCoroutine(ScreenshotTour(shots));
            }
            string soak = GetArg("-nbsoak");
            float soakSeconds;
            if (!string.IsNullOrEmpty(soak) && float.TryParse(soak, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out soakSeconds))
            {
                Application.runInBackground = true;
                Application.logMessageReceived += CountErrors;
                StartCoroutine(SoakRun(soakSeconds));
            }
        }

        void SetupDisplay()
        {
            cam = Camera.main;
            if (cam == null)
            {
                var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
                cam = camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
            }
            cam.orthographic = true;
            cam.orthographicSize = 1f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color32(7, 6, 15, 255);
            cam.transform.SetPositionAndRotation(new Vector3(0f, 0f, -10f), Quaternion.identity);
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 50f;
            if (FindAnyObjectByType<AudioListener>() == null) cam.gameObject.AddComponent<AudioListener>();

            var shader = Resources.Load<Shader>("NeonByte/NeonCRT");
            usingCrtShader = shader != null && shader.isSupported;
            if (!usingCrtShader)
            {
                Debug.LogWarning("[NeonByte] CRT shader unavailable; falling back to an unlit shader.");
                shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader == null) shader = Shader.Find("Unlit/Texture");
            }
            material = new Material(shader) { name = "NeonByteScreen" };

            quadMesh = new Mesh { name = "NeonByteQuad" };
            quadMesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f)
            };
            // Canvas rows are stored top-down, so the top of the quad samples v = 0.
            quadMesh.uv = new[] { new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 0f), new Vector2(1f, 0f) };
            quadMesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            quadMesh.RecalculateBounds();

            var go = new GameObject("Screen");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = quadMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            screen = go.transform;
        }

        void Update()
        {
            frameWatch.Restart();
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            InputState st = input.Read(dt, ScreenToCanvas);
            if (hasInjected)
            {
                st = injected;
                hasInjected = false;
            }
            else if (scripted)
            {
                st = InputState.None;
            }

            audioDirector.MusicVolume = settings.Music;
            audioDirector.SfxVolume = settings.Sfx;
            audioDirector.Update(dt);
            core.IsFullscreen = Screen.fullScreen;
            core.Update(dt, st);
            if (core.State != lastState)
            {
                lastState = core.State;
                input.SuppressRepeatUntilRelease();
            }

            if (core.RequestFullscreenToggle)
            {
                core.RequestFullscreenToggle = false;
                ToggleFullscreen();
            }
            if (core.RequestQuit)
            {
                core.RequestQuit = false;
                Quit();
            }

            core.Render();
            canvas.Upload();
            FitScreen();
            UpdateMaterial();

            float ms = (float)frameWatch.Elapsed.TotalMilliseconds;
            avgFrameMs = avgFrameMs <= 0f ? ms : Mathf.Lerp(avgFrameMs, ms, 0.05f);
            peakFrameMs = Mathf.Max(peakFrameMs * 0.995f, ms);
        }

        void ToggleFullscreen()
        {
            if (Screen.fullScreen)
            {
                Screen.fullScreenMode = FullScreenMode.Windowed;
                Screen.SetResolution(1280, 720, FullScreenMode.Windowed);
            }
            else
            {
                var r = Screen.currentResolution;
                Screen.SetResolution(r.width, r.height, FullScreenMode.FullScreenWindow);
            }
        }

        void FitScreen()
        {
            float screenAspect = (float)Screen.width / Mathf.Max(1, Screen.height);
            float canvasAspect = (float)CanvasW / CanvasH;
            float viewH = 2f * cam.orthographicSize, viewW = viewH * screenAspect;
            float qw, qh;
            if (screenAspect > canvasAspect)
            {
                qh = viewH;
                qw = qh * canvasAspect;
            }
            else
            {
                qw = viewW;
                qh = qw / canvasAspect;
            }
            screen.localScale = new Vector3(qw, qh, 1f);
            screen.position = Vector3.zero;
            float pw = qw / viewW * Screen.width, ph = qh / viewH * Screen.height;
            quadPixels = new Rect((Screen.width - pw) * 0.5f, (Screen.height - ph) * 0.5f, pw, ph);
        }

        void UpdateMaterial()
        {
            material.SetTexture(MainTexId, canvas.Texture);
            if (!usingCrtShader)
            {
                if (material.HasProperty(BaseMapId)) material.SetTexture(BaseMapId, canvas.Texture);
                return;
            }
            material.SetTexture(GlowTexId, canvas.GlowTexture);
            bool crt = settings.Crt;
            material.SetFloat(ScanlineId, crt ? 0.22f : 0f);
            material.SetFloat(VignetteId, crt ? 0.32f : 0.12f);
            material.SetFloat(CurvatureId, crt ? 0.035f : 0f);
            material.SetFloat(GlowStrengthId, 1.25f);
            material.SetFloat(ChromaId, 0.25f + core.GlitchAmount * 2.5f);
            material.SetFloat(PixelScaleId, quadPixels.height / CanvasH);
            material.SetVector(CanvasSizeId, new Vector4(CanvasW, CanvasH, 0f, 0f));
        }

        Vector2 ScreenToCanvas(Vector2 p)
        {
            if (quadPixels.width <= 0f) return new Vector2(-1f, -1f);
            float u = (p.x - quadPixels.x) / quadPixels.width;
            float v = (p.y - quadPixels.y) / quadPixels.height;
            return new Vector2(u * CanvasW, (1f - v) * CanvasH);
        }

        void OnApplicationFocus(bool focus)
        {
            if (!focus && core != null && !scripted) core.OnFocusLost();
        }

        void OnDestroy()
        {
            if (canvas != null) canvas.ReleaseTextures();
            if (material != null) Destroy(material);
            if (quadMesh != null) Destroy(quadMesh);
            if (audioDirector != null) audioDirector.Dispose();
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        static bool HasArg(string name)
        {
            foreach (string a in Environment.GetCommandLineArgs())
                if (string.Equals(a, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static string GetArg(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            return null;
        }

        // ------------------------------------------------------------------ scripted screenshot tour

        void Inject(InputState s)
        {
            injected = s;
            hasInjected = true;
        }

        IEnumerator Shot(string folder, string name)
        {
            yield return new WaitForEndOfFrame();
            string path = Path.Combine(folder, name + ".png");
            ScreenCapture.CaptureScreenshot(path);
            Debug.Log("[NeonByte] captured " + path + " | state=" + core.State + " fps=" + (1f / Mathf.Max(0.0001f, Time.smoothDeltaTime)).ToString("F0")
                      + " cpu=" + avgFrameMs.ToString("F2") + "ms peak=" + peakFrameMs.ToString("F2") + "ms | " + audioDirector.Describe());
            yield return null;
        }

        int loggedErrors;

        void CountErrors(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) loggedErrors++;
        }

        /// <summary>Plays real runs on autopilot for a while (deaths, game over, retry) and logs stability numbers.</summary>
        IEnumerator SoakRun(float seconds)
        {
            scripted = true;
            yield return new WaitForSeconds(2f);
            core.DebugAutopilot = true;
            core.DebugStartRun();
            float start = Time.unscaledTime;
            int runs = 1, best = 0, frames = 0;
            float worst = 0f, nextLog = start + 30f;
            while (Time.unscaledTime - start < seconds)
            {
                frames++;
                worst = Mathf.Max(worst, avgFrameMs);
                best = Mathf.Max(best, core.Game.Score);
                if (core.State == UiState.GameOver && core.StateTime > 1f)
                {
                    Inject(new InputState { Confirm = true });
                    runs++;
                    yield return new WaitForSeconds(0.5f);
                }
                if (Time.unscaledTime > nextLog)
                {
                    nextLog += 30f;
                    Debug.Log("[NeonByte] soak t=" + (Time.unscaledTime - start).ToString("F0") + "s runs=" + runs + " state=" + core.State
                              + " len=" + core.Game.Body.Count + " level=" + core.Game.Level + " cpu=" + avgFrameMs.ToString("F2") + "ms peak=" + peakFrameMs.ToString("F2")
                              + "ms mem=" + (GC.GetTotalMemory(false) / (1024 * 1024)) + "MB | " + audioDirector.Describe());
                }
                yield return null;
            }
            Debug.Log("[NeonByte] SOAK DONE seconds=" + seconds + " runs=" + runs + " bestScore=" + best + " frames=" + frames
                      + " avgFps=" + (frames / seconds).ToString("F0") + " worstAvgCpu=" + worst.ToString("F2") + "ms errors=" + loggedErrors);
            Application.Quit();
        }

        IEnumerator ScreenshotTour(string folder)
        {
            scripted = true;
            Directory.CreateDirectory(folder);
            yield return new WaitForSeconds(3.0f);
            yield return Shot(folder, "player_01_title");
            Inject(new InputState { Any = true, Confirm = true });
            yield return new WaitForSeconds(1.2f);
            yield return Shot(folder, "player_02_menu");
            core.DebugAutopilot = true;
            core.DebugStartRun();
            yield return new WaitForSeconds(1.0f);
            yield return Shot(folder, "player_03_countdown");
            yield return new WaitForSeconds(9.0f);
            yield return Shot(folder, "player_04_play");
            core.DebugShowLevelUp();
            yield return new WaitForSeconds(0.45f);
            yield return Shot(folder, "player_05_levelup");
            yield return new WaitForSeconds(2.0f);
            core.DebugPause();
            yield return new WaitForSeconds(0.5f);
            yield return Shot(folder, "player_06_pause");
            Inject(new InputState { Pause = true });
            yield return new WaitForSeconds(0.3f);
            core.DebugKill();
            yield return new WaitForSeconds(0.5f);
            yield return Shot(folder, "player_07_dying");
            yield return new WaitForSeconds(2.2f);
            yield return Shot(folder, "player_08_gameover");
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
        }
    }
}
