using BepInEx;
using BepInEx.Configuration;
using RoR2;
using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;
using Path = System.IO.Path;

[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
public class EngiVideoPlugin : BaseUnityPlugin
{
    public const string PluginGuid = "com.hibiscus.engineergaming";
    public const string PluginName = "EngineerGaming";
    public const string PluginVersion = "1.1.1";

    private static readonly string[] NonGameplayScenes =
    {
        "title", "splash", "intro", "outro", "lobby", "loadingbasic",
        "logbook", "crystalworld", "eclipseworld", "infinitetowerresultsscene", "empty"
    };

    private GameObject _canvasGO;
    private GameObject _videoGO;
    private VideoPlayer _videoPlayer;
    private AudioSource _audioSource;
    private RawImage _rawImage;
    private RenderTexture _rt;

    private bool _userWantsVideo;
    private bool _onLeft = true;
    private bool _hudReady;
    private float _nextPlaybackCheck;

    private ConfigEntry<KeyboardShortcut> _toggleKey;
    private ConfigEntry<KeyboardShortcut> _swapSideKey;
    private ConfigEntry<bool> _startEnabled;
    private ConfigEntry<bool> _showInMenus;
    private ConfigEntry<bool> _allCharacters;
    private bool _localIsEngi;
    private ConfigEntry<float> _heightPercent;
    private ConfigEntry<float> _margin;
    private ConfigEntry<float> _volume;
    private ConfigEntry<string> _fileName;

    void Awake()
    {
        BindConfig();

        _userWantsVideo = _startEnabled.Value;

        CreateVideoHud();

        SceneManager.sceneLoaded += OnSceneLoaded;
        CharacterBody.onBodyStartGlobal += OnBodyStart;
        ApplyVisibility();
    }

    private void OnBodyStart(CharacterBody body)
    {
        if (!body.isPlayerControlled || !body.hasEffectiveAuthority) return;
        _localIsEngi = body.bodyIndex == BodyCatalog.FindBodyIndex("EngiBody");
        ApplyVisibility();
    }

    private void BindConfig()
    {
        _toggleKey = Config.Bind("Controls", "ToggleKey", new KeyboardShortcut(KeyCode.F7),
            "Show/hide the video overlay.");
        _swapSideKey = Config.Bind("Controls", "SwapSideKey", new KeyboardShortcut(KeyCode.F8),
            "Move the overlay between the left and right edge of the screen.");

        _startEnabled = Config.Bind("Display", "StartEnabled", true,
            "Show the overlay automatically when a stage starts, without pressing the toggle key.");
        _showInMenus = Config.Bind("Display", "ShowInMenus", false,
            "Also show the overlay in the main menu and other non-gameplay scenes.");
        _allCharacters = Config.Bind("Display", "AllCharacters", false,
            "Show the overlay during a run for every survivor, not only for Engineer.");
        _heightPercent = Config.Bind("Display", "HeightPercent", 55f,
            new ConfigDescription("Overlay height as a percentage of the screen height. Width follows the video's own aspect ratio.",
                new AcceptableValueRange<float>(10f, 100f)));
        _margin = Config.Bind("Display", "Margin", 20f,
            new ConfigDescription("Distance in pixels between the overlay and the screen edge.",
                new AcceptableValueRange<float>(0f, 500f)));

        _volume = Config.Bind("Audio", "Volume", 0.5f,
            new ConfigDescription("Volume of the video's audio track.", new AcceptableValueRange<float>(0f, 1f)));

        _fileName = Config.Bind("Video", "FileName", "video.mp4",
            "Name of the video file inside the mod folder. If it is missing, the first video file found in that folder is used.");
    }

    private string ResolveVideoPath()
    {
        string modDir = Path.GetDirectoryName(Info.Location);
        if (string.IsNullOrEmpty(modDir)) return null;

        string preferred = Path.Combine(modDir, _fileName.Value);
        if (File.Exists(preferred)) return preferred;

        foreach (string pattern in new[] { "*.mp4", "*.webm", "*.mov", "*.m4v" })
        {
            string[] found = Directory.GetFiles(modDir, pattern);
            if (found.Length > 0)
            {
                Logger.LogWarning(_fileName.Value + " not found, falling back to " + Path.GetFileName(found[0]) + ".");
                return found[0];
            }
        }

        Logger.LogError("No video file found in " + modDir + ". Put a video named " + _fileName.Value + " there.");
        return null;
    }

    private void CreateVideoHud()
    {
        string videoPath = ResolveVideoPath();
        if (videoPath == null) return;

        _canvasGO = new GameObject("EngineerGamingCanvas");
        DontDestroyOnLoad(_canvasGO);
        Canvas canvas = _canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 9999;

        GameObject rawGO = new GameObject("VideoRaw");
        rawGO.transform.SetParent(_canvasGO.transform, false);
        _rawImage = rawGO.AddComponent<RawImage>();
        _rawImage.color = Color.white;
        _rawImage.raycastTarget = false;

        _videoGO = new GameObject("VideoPlayer");
        _videoGO.transform.SetParent(_canvasGO.transform, false);
        _videoGO.SetActive(false);

        _audioSource = _videoGO.AddComponent<AudioSource>();
        _audioSource.playOnAwake = false;
        _audioSource.spatialBlend = 0f;
        _audioSource.volume = _volume.Value;

        _videoPlayer = _videoGO.AddComponent<VideoPlayer>();
        _videoPlayer.playOnAwake = false;
        _videoPlayer.isLooping = true;
        _videoPlayer.waitForFirstFrame = true;
        _videoPlayer.source = VideoSource.Url;
        _videoPlayer.url = videoPath;
        _videoPlayer.renderMode = VideoRenderMode.RenderTexture;
        _videoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
        _videoPlayer.SetTargetAudioSource(0, _audioSource);
        _videoPlayer.EnableAudioTrack(0, true);
        _videoPlayer.prepareCompleted += OnVideoPrepared;
        _videoPlayer.errorReceived += OnVideoError;

        _videoGO.SetActive(true);

        EnsureRenderTexture(360, 640);
        UpdateVideoPosition();

        _hudReady = true;
        _canvasGO.SetActive(false);
        Logger.LogInfo("Video overlay ready (" + Path.GetFileName(videoPath) + ").");
    }

    private void EnsureRenderTexture(int width, int height)
    {
        if (width <= 0 || height <= 0) return;
        if (_rt != null && _rt.width == width && _rt.height == height) return;

        RenderTexture old = _rt;
        _rt = new RenderTexture(width, height, 0, RenderTextureFormat.Default);
        _rt.Create();

        if (_videoPlayer != null) _videoPlayer.targetTexture = _rt;
        if (_rawImage != null) _rawImage.texture = _rt;

        if (old != null)
        {
            old.Release();
            Destroy(old);
        }
    }

    private void OnVideoPrepared(VideoPlayer vp)
    {
        int w = (int)vp.width;
        int h = (int)vp.height;
        if (w > 0 && h > 0) EnsureRenderTexture(w, h);

        ResizeOverlay();

        if (_canvasGO != null && _canvasGO.activeSelf && !vp.isPlaying) vp.Play();
    }

    private void OnVideoError(VideoPlayer vp, string message)
    {
        Logger.LogError("VideoPlayer error: " + message);
    }

    private void ResizeOverlay()
    {
        if (_rawImage == null) return;

        float aspect = 9f / 16f;
        if (_rt != null && _rt.height > 0) aspect = (float)_rt.width / _rt.height;

        float height = Screen.height * (_heightPercent.Value / 100f);
        _rawImage.rectTransform.sizeDelta = new Vector2(height * aspect, height);
    }

    private static bool IsGameplayScene(Scene scene)
    {
        try
        {
            SceneDef def = SceneCatalog.GetSceneDefFromScene(scene);
            if (def == null) def = SceneCatalog.FindSceneDef(scene.name);
            if (def != null)
            {
                return def.sceneType == SceneType.Stage
                    || def.sceneType == SceneType.UntimedStage
                    || def.sceneType == SceneType.Intermission
                    || def.sceneType == SceneType.TimedIntermission;
            }
        }
        catch (Exception)
        {
        }

        string name = scene.name;
        if (string.IsNullOrEmpty(name)) return false;
        foreach (string menuScene in NonGameplayScenes)
        {
            if (name.Equals(menuScene, StringComparison.OrdinalIgnoreCase)) return false;
        }
        return true;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!_hudReady) CreateVideoHud();
        _localIsEngi = false; // ponytail: re-detected when the player's body spawns
        ApplyVisibility(scene);
    }

    private void ApplyVisibility()
    {
        ApplyVisibility(SceneManager.GetActiveScene());
    }

    private void ApplyVisibility(Scene scene)
    {
        if (!_hudReady || _canvasGO == null) return;

        bool sceneAllows = IsGameplayScene(scene)
            ? _allCharacters.Value || _localIsEngi
            : _showInMenus.Value;
        bool shouldShow = _userWantsVideo && sceneAllows;

        if (_canvasGO.activeSelf != shouldShow) _canvasGO.SetActive(shouldShow);

        if (_videoPlayer == null) return;

        if (shouldShow)
        {
            ResizeOverlay();
            if (_audioSource != null) _audioSource.volume = _volume.Value;

            if (!_videoPlayer.isPrepared) _videoPlayer.Prepare();
            else if (!_videoPlayer.isPlaying) _videoPlayer.Play();
        }
        else if (_videoPlayer.isPlaying)
        {
            _videoPlayer.Pause();
        }
    }

    void Update()
    {
        if (!_hudReady) return;

        if (_toggleKey.Value.IsDown())
        {
            _userWantsVideo = !_userWantsVideo;
            ApplyVisibility();
            Logger.LogInfo("Video overlay " + (_userWantsVideo ? "enabled" : "disabled") + ".");
        }

        if (_swapSideKey.Value.IsDown())
        {
            _onLeft = !_onLeft;
            UpdateVideoPosition();
        }

        KeepPlayingWhileVisible();
    }

    private void KeepPlayingWhileVisible()
    {
        if (_canvasGO == null || !_canvasGO.activeSelf) return;
        if (_videoPlayer == null || _videoPlayer.isPlaying) return;
        if (Time.unscaledTime < _nextPlaybackCheck) return;

        _nextPlaybackCheck = Time.unscaledTime + 1f;

        if (_videoPlayer.isPrepared) _videoPlayer.Play();
        else _videoPlayer.Prepare();
    }

    private void UpdateVideoPosition()
    {
        if (_rawImage == null) return;

        RectTransform rect = _rawImage.rectTransform;
        float anchorX = _onLeft ? 0f : 1f;
        float x = _onLeft ? _margin.Value : -_margin.Value;

        rect.anchorMin = new Vector2(anchorX, 0.5f);
        rect.anchorMax = new Vector2(anchorX, 0.5f);
        rect.pivot = new Vector2(anchorX, 0.5f);
        rect.anchoredPosition = new Vector2(x, 0f);
    }

    void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        CharacterBody.onBodyStartGlobal -= OnBodyStart;

        if (_videoPlayer != null)
        {
            _videoPlayer.prepareCompleted -= OnVideoPrepared;
            _videoPlayer.errorReceived -= OnVideoError;
        }

        if (_rt != null)
        {
            _rt.Release();
            Destroy(_rt);
            _rt = null;
        }
    }
}
