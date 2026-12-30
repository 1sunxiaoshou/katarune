using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace Katarune.Avatar
{
    public sealed class AvatarBootstrap : MonoBehaviour
    {
        private AvatarCommandLine _options;
        private AvatarSceneRig _sceneRig;
        private AvatarBehaviorController _behavior;
        private AvatarVisualController _visuals;
        private AvatarMotionController _motions;
        private AvatarRuntimeSession _session;
        private AvatarRuntimeFacade _facade;
        private AvatarWindow _avatarWindow;
        private AvatarSpeechPlayer _speech;
        private bool _captureStarted;
        private bool _initialActionRequested;
        private bool _movementRangeStarted;
        private bool _quitRequested;

        public IAvatarRuntimeFacade Runtime => _facade;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            if (FindFirstObjectByType<AvatarBootstrap>() == null
                && FindFirstObjectByType<AvatarSceneRig>() != null)
            {
                new GameObject("Katarune Avatar Runtime").AddComponent<AvatarBootstrap>();
            }
        }

        private async void Start()
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
#if UNITY_EDITOR
                var practice = GetComponent<PracticeSceneController>();
                if (practice) args = new[] { "--opaque-window" };
#endif
                var validateIndex = Array.IndexOf(args, "--validate-package");
                if (validateIndex >= 0) { await ValidatePackage(args, validateIndex); return; }
                _options = AvatarCommandLine.Parse(args);
#if !UNITY_EDITOR
                // Keep the displayed avatar responsive while a candidate is loading.
                Application.backgroundLoadingPriority = UnityEngine.ThreadPriority.Low;
                AsyncInstantiateOperation.SetIntegrationTimeMS(2f);
#endif
                _sceneRig = FindFirstObjectByType<AvatarSceneRig>();
                if (_sceneRig == null)
                {
                    throw new InvalidOperationException(
                        "The startup scene must contain AvatarSceneRig on the avatar camera.");
                }
                _sceneRig.Configure(_options.TransparentWindow || OfflineCapture);
                if (OfflineCapture)
                {
                    FindFirstObjectByType<AvatarWindow>()?.SetLiveOutput(true);
                }
                if (_options.TransparentWindow)
                {
                    _avatarWindow = FindFirstObjectByType<AvatarWindow>();
                    if (_avatarWindow == null)
                    {
                        throw new InvalidOperationException(
                            "The startup scene must contain the configured UniWindowController prefab and AvatarWindow.");
                    }
                }

                _behavior = gameObject.AddComponent<AvatarBehaviorController>();
                _motions = gameObject.AddComponent<AvatarMotionController>();
                var packageFile = Environment.GetEnvironmentVariable("KATARUNE_CHARACTER_PACKAGE");
                if (string.IsNullOrWhiteSpace(packageFile) && _options.MovementRange)
                {
                    var bundled = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? string.Empty, "Character", "package.json");
                    if (File.Exists(bundled)) packageFile = bundled;
                }
#if UNITY_EDITOR
                var loadExternalMotions = !practice && string.IsNullOrWhiteSpace(packageFile);
#else
                var loadExternalMotions = string.IsNullOrWhiteSpace(packageFile);
#endif
                if (loadExternalMotions)
                    await _motions.LoadExternalPacksAsync(_options.MotionPacksDirectory ?? AvatarMotionPacks.DefaultDirectory, destroyCancellationToken);
                destroyCancellationToken.ThrowIfCancellationRequested();
                _behavior.SetMotionSource(_motions);
                _visuals = gameObject.AddComponent<AvatarVisualController>();
                _visuals.Configure(
                    softOutlineEnabled: _options.SoftOutlineEnabled);
                var presentation = new AvatarPresentationSettings(_options.SoftOutlineEnabled);
                var loader = new AvatarModelLoader(_visuals, _motions);
                _session = new AvatarRuntimeSession(
                    loader,
                    _sceneRig,
                    _behavior,
                    _visuals,
                    _motions,
                    destroyCancellationToken);
                _facade = new AvatarRuntimeFacade(
                    _session,
                    _behavior,
                    _visuals,
                    _sceneRig,
                    _motions,
                    presentation);
#if UNITY_EDITOR
                if (practice)
                {
                    await practice.LoadAsync(_facade, _sceneRig, destroyCancellationToken);
                    return;
                }
#endif
#if KATARUNE_OFFLINE_CAPTURE || UNITY_EDITOR
                var batch = Environment.GetEnvironmentVariable("KATARUNE_CAPTURE_BATCH");
                if (OfflineCapture && !string.IsNullOrWhiteSpace(batch))
                {
                    _captureStarted = true;
                    await new AvatarBatchCapture(_facade, _sceneRig, destroyCancellationToken).Run(batch);
                    Application.Quit(0);
                    return;
                }
#endif
                _speech = new GameObject("Avatar Speech").AddComponent<AvatarSpeechPlayer>();
                _speech.transform.SetParent(transform);
                _speech.Configure(_facade);
                var speechCapture = Environment.GetEnvironmentVariable("KATARUNE_SPEECH_CAPTURE");
                if (!string.IsNullOrWhiteSpace(speechCapture))
                    _speech.gameObject.AddComponent<AvatarSpeechCapture>().Configure(speechCapture, _facade, _speech);
                var controlPipe = Environment.GetEnvironmentVariable("KATARUNE_AVATAR_PIPE");
                if (!string.IsNullOrWhiteSpace(controlPipe))
                    gameObject.AddComponent<AvatarControlConnection>().Configure(_facade, controlPipe, _speech);

                var initialModelPath = ResolveInitialModelPath(_options.ModelPath, Application.dataPath);
                if (!string.IsNullOrWhiteSpace(packageFile))
                {
                    var pkg = JsonUtility.FromJson<AvatarCharacterPackage>(File.ReadAllText(packageFile));
                    ResolvePackagePaths(pkg, Path.GetDirectoryName(Path.GetFullPath(packageFile)));
                    _ = _facade.LoadPackageAsync(pkg, destroyCancellationToken);
                }
                else if (!string.IsNullOrWhiteSpace(initialModelPath)) _ = _facade.LoadAsync(initialModelPath);
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                Debug.LogException(error);
                if (_options != null && _options.ExitOnError) Application.Quit(1);
            }
        }

        [Serializable] private sealed class PackageValidationResult { public bool ok; public string error; }
        private async System.Threading.Tasks.Task ValidatePackage(string[] args, int inputIndex)
        {
            var outputIndex = Array.IndexOf(args, "--validation-result");
            if (inputIndex + 1 >= args.Length || outputIndex < 0 || outputIndex + 1 >= args.Length) { Application.Quit(1); return; }
            var report = new PackageValidationResult();
            AvatarLoadCandidate candidate = null;
            try
            {
                var package = JsonUtility.FromJson<AvatarCharacterPackage>(File.ReadAllText(args[inputIndex + 1]));
                var conversionIndex = Array.IndexOf(args, "--converted-vrm");
                if (conversionIndex >= 0)
                {
                    if (conversionIndex + 1 >= args.Length)
                        throw new ArgumentException("Missing converted VRM destination.");
                    var destination = args[conversionIndex + 1];
                    LegacyVrmConverter.Convert(package.model, destination);
                    package.model = destination;
                    var resultDirectory = Path.GetDirectoryName(Path.GetFullPath(args[outputIndex + 1]));
                    File.WriteAllText(Path.Combine(resultDirectory, "conversion-complete"), "");
                }
                _motions = gameObject.AddComponent<AvatarMotionController>();
                _visuals = gameObject.AddComponent<AvatarVisualController>();
                _visuals.Configure(softOutlineEnabled: false);
                var loader = new AvatarModelLoader(_visuals, _motions);
                candidate = await loader.LoadPackageAsync(package, new AvatarPresentationSettings(false), destroyCancellationToken);
                candidate.Model.Motion.Tick(1f / 30f);
                report.ok = true;
            }
            catch (Exception error) { report.error = error.Message; Debug.LogException(error); }
            finally
            {
                candidate?.Dispose();
                File.WriteAllText(args[outputIndex + 1], JsonUtility.ToJson(report));
                Application.Quit(report.ok ? 0 : 1);
            }
        }

        private void Update()
        {
            if (_facade == null || _options == null) return;
            var snapshot = _facade.Snapshot;
            if (!_initialActionRequested
                && _options.InitialAction != null
                && snapshot.RuntimeState == AvatarRuntimeState.Ready)
            {
                _initialActionRequested = true;
                var result = _facade.RequestAction(_options.InitialAction);
                if (result.Outcome != AvatarActionRequestOutcome.Started)
                {
                    Debug.LogError($"Initial action failed: {result.Error}");
                    if (_options.ExitOnError) Application.Quit(1);
                    return;
                }
            }
            if (!_captureStarted
                && !string.IsNullOrWhiteSpace(_options.ScreenshotPath)
                && snapshot.RuntimeState == AvatarRuntimeState.Ready)
            {
                _captureStarted = true;
                StartCoroutine(CaptureAndFinish());
            }

            if (_options.MovementRange)
            {
                if (!_movementRangeStarted && snapshot.RuntimeState == AvatarRuntimeState.Ready)
                {
                    _movementRangeStarted = true;
                    _sceneRig.SetBackground("movement-range");
                    _sceneRig.SetPresentationMode(true, "center");
                    _sceneRig.SetImmersiveControlEnabled(true);
                }
                else if (_movementRangeStarted
                    && UnityEngine.InputSystem.Keyboard.current?.escapeKey.wasPressedThisFrame == true)
                {
                    Application.Quit(0);
                    return;
                }
            }
            if (!_quitRequested && _options.ExitOnError && snapshot.RuntimeState == AvatarRuntimeState.Error)
            {
                _quitRequested = true;
                Application.Quit(1);
            }
        }

        private bool OfflineCapture => Application.isBatchMode && _options.ExitAfterCapture &&
            !_options.TransparentWindow && !string.IsNullOrEmpty(_options.ScreenshotPath) &&
            !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("KATARUNE_CAPTURE_VIEW"));

        private IEnumerator CaptureAndFinish()
        {
            if (OfflineCapture)
            {
                Time.captureFramerate = 30;
                var view = Environment.GetEnvironmentVariable("KATARUNE_CAPTURE_VIEW");
                var desktop = view == "desktop";
                var portrait = Environment.GetEnvironmentVariable("KATARUNE_PACK_IMAGES") == "1";
                if (!desktop && !AvatarCameraViews.IsSupported(view))
                {
                    Debug.LogError("Unknown capture view.");
                    Application.Quit(1);
                    yield break;
                }
                if (desktop && !portrait)
                {
                    _sceneRig.SetDesktopPose(0, 0);
                    _sceneRig.SetDesktopPlacement(.5f, .5f, .85f);
                }
                _sceneRig.SetPresentationMode(!desktop, desktop ? "center" : view);
                if (!desktop)
                {
                    // Camera and backdrop transitions use the wall clock in interactive mode.
                    // Settle them without advancing the character or the effect clocks.
                    _sceneRig.AdvancePresentation(1f);
                    _sceneRig.GetComponent<AvatarImmersiveBackdrop>()?.Advance(1f);
                }
                // EndOfFrame and native window messages are unavailable on a headless player.
                // Read the evaluated pose directly through the regular URP camera.
                var frames = Mathf.Max(1, Mathf.RoundToInt(_options.CaptureDelaySeconds * Time.captureFramerate));
                var series = Environment.GetEnvironmentVariable("KATARUNE_CAPTURE_SERIES") == "1" && !portrait;
                var output = _options.ScreenshotPath;
                for (int i = 1; i <= frames; i++)
                {
                    yield return null;
                    if (!series && i != frames) continue;
                    try
                    {
                        if (portrait) _sceneRig.CapturePackageImages(output);
                        else
                        {
                            var file = i == frames ? output : Path.ChangeExtension(output, i.ToString("D4") + ".png");
                            _sceneRig.AdvancePresentation(0f);
                            var camera = _sceneRig.GetComponent<Camera>();
                            var image = AvatarSpeechCapture.RenderCamera(camera, Screen.width, Screen.height, desktop);
                            try { File.WriteAllBytes(file, image.EncodeToPNG()); }
                            finally { Destroy(image); }
                        }
                    }
                    catch (Exception error)
                    {
                        Debug.LogException(error);
                        Application.Quit(1);
                        yield break;
                    }
                }
                Debug.Log($"KATARUNE_CAPTURE view={view} frames={frames}");
                Application.Quit(0);
                yield break;
            }
            if (_options.CaptureDelaySeconds > 0f)
            {
                yield return new WaitForSecondsRealtime(_options.CaptureDelaySeconds);
            }
            yield return null;
            yield return new WaitForEndOfFrame();
            if (_options.ExitAfterCapture && Environment.GetEnvironmentVariable("KATARUNE_PACK_IMAGES") == "1")
                _sceneRig.CapturePackageImages(_options.ScreenshotPath);
            else _sceneRig.Capture(_options.ScreenshotPath);
            const int maximumWaitFrames = 300;
            for (var frame = 0; frame < maximumWaitFrames; frame += 1)
            {
                if (File.Exists(_options.ScreenshotPath) && new FileInfo(_options.ScreenshotPath).Length > 0)
                {
                    Debug.Log($"KATARUNE_AVATAR_SCREENSHOT path={_options.ScreenshotPath}");
                    if (_options.ExitAfterCapture) Application.Quit(0);
                    yield break;
                }
                yield return null;
            }

            Debug.LogError($"Timed out waiting for screenshot: {_options.ScreenshotPath}");
            if (_options.ExitAfterCapture) Application.Quit(2);
        }

        internal static void ResolvePackagePaths(AvatarCharacterPackage package, string root)
        {
            if (package == null || string.IsNullOrWhiteSpace(root)) return;
            string Fix(string value) => string.IsNullOrWhiteSpace(value) || Path.IsPathRooted(value)
                ? value : Path.GetFullPath(Path.Combine(root, value));
            package.model = Fix(package.model);
            if (package.actions == null) return;
            foreach (var action in package.actions)
            {
                var p = action?.playback;
                if (p == null) continue;
                p.motion = Fix(p.motion);
                p.enter = Fix(p.enter);
                p.exit = Fix(p.exit);
                p.audio = Fix(p.audio);
                p.subtitles = Fix(p.subtitles);
                if (p.camera != null) p.camera.file = Fix(p.camera.file);
            }
        }

        internal static string ResolveInitialModelPath(string requestedPath, string assetsPath)
        {
            if (!string.IsNullOrWhiteSpace(requestedPath)) return requestedPath;
            if (string.IsNullOrWhiteSpace(assetsPath)) return null;

#if UNITY_EDITOR
            var localDefaultPath = AvatarDefaultAssets.EditorModelPath(assetsPath);
            return File.Exists(localDefaultPath) ? localDefaultPath : null;
#else
            return null;
#endif
        }

        private void OnDestroy()
        {
            _speech?.Release();
            _facade?.Dispose();
            _facade = null;
            _session = null;
        }
    }
}
