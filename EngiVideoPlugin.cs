using BepInEx;
using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

[BepInPlugin("com.you.hudvideo", "HUD Video (Debuggable)", "0.1.1")]
public class EngiVideoPlugin : BaseUnityPlugin
{
    private GameObject _canvasGO;
    private VideoPlayer _videoPlayer;
    private RenderTexture _rt;
    private RawImage _rawImage;
    private AudioSource _audioSource;
    private bool _onLeft = true;

    private string _localRelativePath = Path.Combine("BepInEx", "plugins", "HudVideo", "video.mp4");

    void Awake()
    {
        Logger.LogInfo("HudVideoPlugin Awake");
        try
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string localFull = Path.Combine(baseDir, _localRelativePath);
        }
        catch (Exception ex)
        {
        }

        CreateVideoHud();
        if (_canvasGO != null) _canvasGO.SetActive(false);

        SceneManager.sceneLoaded += OnSceneLoaded;
    }


    private void CreateVideoHud()
    {
        string dllPath = Path.GetDirectoryName(Info.Location);
        string videoPath = Path.Combine(dllPath, "video.mp4");


        if (!File.Exists(videoPath))
        {
            return;
        }

        _canvasGO = new GameObject("HUDVideoCanvas");
        var canvas = _canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 9999;
        canvas.pixelPerfect = false;
        _canvasGO.AddComponent<CanvasScaler>();
        _canvasGO.AddComponent<GraphicRaycaster>();
        DontDestroyOnLoad(_canvasGO);

        var rawGO = new GameObject("VideoRaw");
        rawGO.transform.SetParent(_canvasGO.transform, false);
        _rawImage = rawGO.AddComponent<RawImage>();
        _rawImage.texture = _rt;
        _rawImage.color = Color.white;
        _rawImage.raycastTarget = false;

        var rect = rawGO.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 0.5f);     
        rect.anchorMax = new Vector2(0f, 0.5f);
        rect.pivot = new Vector2(0f, 0.5f);     
        rect.anchoredPosition = new Vector2(20, 0);    

        var videoGO = new GameObject("VideoPlayer");
        videoGO.transform.SetParent(_canvasGO.transform);

        _rt = new RenderTexture(360, 640, 0, RenderTextureFormat.Default);
        _rt.Create();
        _rawImage.texture = _rt;
        _rawImage.SetNativeSize();

        _videoPlayer = videoGO.AddComponent<VideoPlayer>();

        _videoPlayer.url = videoPath;
        _videoPlayer.waitForFirstFrame = true;
        _videoPlayer.playOnAwake = false;
        _videoPlayer.isLooping = true;
        _videoPlayer.renderMode = VideoRenderMode.RenderTexture;
        _videoPlayer.targetTexture = _rt;

        _audioSource = videoGO.AddComponent<AudioSource>();
        _audioSource.playOnAwake = false;
        _audioSource.spatialBlend = 0f;   
        _audioSource.volume = 1f;
        _videoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
        _videoPlayer.SetTargetAudioSource(0, _audioSource);
        _videoPlayer.EnableAudioTrack(0, true);

        _videoPlayer.prepareCompleted += OnVideoPrepared;
        _videoPlayer.sendFrameReadyEvents = true;
        _videoPlayer.Play();
    }

    private void OnVideoPrepared(VideoPlayer vp)
    {
        if (_rawImage != null)
        {
            float height = 640;    
            float width = 360;   

            _rawImage.rectTransform.sizeDelta = new Vector2(width, height);

            _rawImage.texture = _rt;
            _rawImage.SetAllDirty();
        }

        if (!_videoPlayer.isPlaying)
        {
            _videoPlayer.Play();
        }

        if (_audioSource != null && !_audioSource.isPlaying)
        {
            _audioSource.Play();
        }
    }


    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (_canvasGO == null) CreateVideoHud();

        if (scene.name.StartsWith("stage"))
        {
            _canvasGO.SetActive(true);

            if (_videoPlayer != null)
            {
                if (!_videoPlayer.isPrepared)
                {
                    _videoPlayer.Prepare();
                }
                else if (!_videoPlayer.isPlaying)
                {
                    _videoPlayer.Play();
                }
            }
        }
        else
        {
            _canvasGO.SetActive(false);
        }
    }


    void Update()
    {
        if (Input.GetKeyDown(KeyCode.F7) && _canvasGO != null)
        {
            bool newState = !_canvasGO.activeSelf;
            _canvasGO.SetActive(newState);

            if (newState && _videoPlayer != null && !_videoPlayer.isPlaying)
            {
                _videoPlayer.Play();
            }
        }
        if (Input.GetKeyDown(KeyCode.F8))
        {
            _onLeft = !_onLeft;
            UpdateVideoPosition();
        }
    }

    private void UpdateVideoPosition()
    {
        if (_rawImage == null) return;
        var rect = _rawImage.rectTransform;

        if (_onLeft)
        {
            rect.anchorMin = new Vector2(0f, 0.5f);
            rect.anchorMax = new Vector2(0f, 0.5f);
            rect.pivot = new Vector2(0f, 0.5f);
            rect.anchoredPosition = new Vector2(20, 0);
        }
        else
        {
            rect.anchorMin = new Vector2(1f, 0.5f);
            rect.anchorMax = new Vector2(1f, 0.5f);
            rect.pivot = new Vector2(1f, 0.5f);
            rect.anchoredPosition = new Vector2(-20, 0);
        }
    }


    void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        if (_rt != null)
        {
            _rt.Release();
        }
    }
}

