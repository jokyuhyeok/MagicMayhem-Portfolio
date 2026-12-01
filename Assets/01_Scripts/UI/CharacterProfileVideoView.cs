using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace UI
{
    // 캐릭터 카드의 초상 자리에서 상태별 영상을 재생한다. 영상이 바뀔 때 두 겹을 겹쳐 크로스페이드한다.
    // 어떤 영상을 언제 틀지(규칙)는 모른다. 호출하는 쪽(PlayerAProfileVideoBinder)이 PlayLoop / PlayOnce만 부른다.
    // 게임 시간(timeScale)과 무관하게 실제 시간으로 흐른다 (히트스톱, 스킬 슬로우 중에도 표정이 멈추지 않는다).
    // 이 오브젝트에는 원형 Mask(배경 그림 포함)를 달아 둔다. 영상 두 겹은 Awake에서 자식으로 만든다.
    public class CharacterProfileVideoView : MonoBehaviour
    {
        private const int LayerCount = 2;
        // 에디터에서 처음 준비할 때나 씬 로딩 직후에는 3초를 넘기기도 해서 넉넉히 둔다
        private const float PrepareTimeout = 10f;
        private const float MaxWaitStep = 0.1f; // 로딩 멈칫으로 한 프레임이 길어도 기다린 시간에 한꺼번에 더하지 않음
        private const float FirstFrameTimeout = 0.5f;

        // 다음 영상 준비(디코딩 시작)에 걸리는 시간을 미리 감안해, 섞기 시작을 이만큼 더 앞당긴다.
        // 이전 영상이 끝에 닿기 전에 섞기가 끝나야 이음새에 틈이 안 보인다
        private const float HandoffLeadSeconds = 0.35f;

        // 처음/끝을 느리게 흘리는 영상은 끝에서 이 시간(영상 시간) 남았을 때 다음 영상으로 넘긴다.
        // 그 구간은 느린 배속이라 실제로는 더 길게 남아서 섞는 시간이 충분하다
        private const float EdgeHandoffRemainSeconds = 0.35f;

        // 앞부분 배속이 1배속으로 풀리는 데 걸리는 시간(영상 시간 기준). 짧을수록 덜컥 느려지는 느낌이 난다
        private const float IntroRampSeconds = 0.12f;

        private sealed class Layer
        {
            public VideoPlayer Player;
            public RenderTexture Texture;
        }

        [Tooltip("초록 배경을 지우는 머티리얼 (UI/ChromaKeyVideo).")]
        [SerializeField] private Material _material;

        [Tooltip("영상을 받는 텍스처 한 변 크기. 영상 원본(960)과 같게 두고 밉맵으로 줄여 그린다. 작게 하면 영상을 한 번 더 줄이게 되어 뭉개진다.")]
        [SerializeField, Min(64)] private int _textureSize = 960;

        [Tooltip("텍스처 세로 크기. 0이면 가로와 같게(정사각형). 영상이 세로로 길면 영상 크기에 맞춰 둔다.")]
        [SerializeField, Min(0)] private int _textureHeight;

        [Tooltip("영상이 바뀔 때 두 겹을 섞는 시간(초). 0이면 바로 바뀐다.")]
        [SerializeField, Min(0f)] private float _fadeSeconds = 0.25f;

        [Tooltip("영상 확대 배율. 1이면 칸에 꽉 차게, 키우면 얼굴 쪽으로 다가간다.")]
        [SerializeField, Min(0.1f)] private float _zoom = 1f;

        [Tooltip("영상 위치 보정(칸 크기 대비 비율). 영상이 위로 올라가게 하려면 y를 양수로.")]
        [SerializeField] private Vector2 _offset = Vector2.zero;

        private readonly Layer[] _layers = new Layer[LayerCount];
        private Coroutine _transition;
        private int _front = -1;
        private int _request;
        private int _shownRequest = -1;

        // 화면에는 두 영상을 한 장으로 섞은 텍스처(_mixTexture) 하나만 그린다.
        // 섞기: 각자 배경을 지운 뒤 색과 투명도를 같이 섞는다 (겹쳐 놓고 투명도만 바꾸면 윤곽이 남았다가 툭 사라지고 속이 비친다)
        private RawImage _display;
        private RenderTexture _mixTexture;
        private Material _blendMaterial;
        private int _mixFront = -1;
        private int _mixPrevious = -1;
        private float _mixFrontWeight = 1f;
        private float _displayAlpha;

        // 지금 보여 주고 싶은 영상. 꺼졌다 켜질 때 다시 틀기 위해 기억해 둔다
        private VideoClip _wantedClip;
        private bool _wantedLoop;
        private Action _wantedFinished;
        private float _wantedIntroEnd;
        private float _wantedIntroSpeed = 1f;
        private float _wantedEdgeSeconds;
        private float _wantedEdgeSpeed = 1f;

        // 반응이 끝나면 돌아갈 바탕 영상. 비어 있는 층에 미리 준비해 둔다 (돌아갈 때 디코딩을 기다리지 않게)
        private VideoClip _returnClip;

        // 마지막으로 요청된 영상 (표시 중이거나 곧 표시될 영상)
        public VideoClip CurrentClip => _wantedClip;

        // 반응이 끝나면 돌아갈 바탕 영상을 알려 둔다. 실제 준비는 지금 하던 전환이 끝난 뒤에 한다
        public void SetReturnClip(VideoClip clip)
        {
            _returnClip = clip;
        }

        private void Awake()
        {
            BuildLayers();
        }

        private void OnEnable()
        {
            if (_wantedClip != null)
            {
                Begin(_wantedClip, _wantedLoop, 0f);
            }
        }

        private void OnDisable()
        {
            if (_transition != null)
            {
                StopCoroutine(_transition);
                _transition = null;
            }

            for (int i = 0; i < LayerCount; i++)
            {
                HideLayer(i);
            }

            SetMix(-1, -1, 1f, 0f);
            _front = -1;
            _shownRequest = -1;
        }

        private void OnDestroy()
        {
            foreach (Layer layer in _layers)
            {
                if (layer != null && layer.Texture != null)
                {
                    layer.Texture.Release();
                    Destroy(layer.Texture);
                }
            }

            if (_mixTexture != null)
            {
                _mixTexture.Release();
                Destroy(_mixTexture);
            }

            if (_blendMaterial != null)
            {
                Destroy(_blendMaterial);
            }
        }

        // 보이는 동안 매 프레임 두 영상을 한 장으로 섞어 그린다
        private void LateUpdate()
        {
            if (_blendMaterial == null || _mixTexture == null || _displayAlpha <= 0f || _mixFront < 0)
            {
                return;
            }

            // _Blend: 0이면 0번 층만, 1이면 1번 층만
            float weightOfLayer1;
            if (_mixPrevious < 0)
            {
                weightOfLayer1 = _mixFront == 1 ? 1f : 0f;
            }
            else
            {
                weightOfLayer1 = _mixFront == 1 ? _mixFrontWeight : 1f - _mixFrontWeight;
            }

            _blendMaterial.SetFloat("_Blend", weightOfLayer1);
            Graphics.Blit(_layers[0].Texture, _mixTexture, _blendMaterial);
        }

        // front 층을 frontWeight만큼, previous 층(없으면 -1)을 나머지만큼 섞어 보이고, 전체 투명도를 alpha로 한다
        private void SetMix(int front, int previous, float frontWeight, float alpha)
        {
            _mixFront = front;
            _mixPrevious = previous;
            _mixFrontWeight = frontWeight;
            _displayAlpha = alpha;

            if (_display != null)
            {
                _display.color = new Color(1f, 1f, 1f, alpha);
            }
        }

        private void Update()
        {
            if (_front < 0 || _shownRequest != _request)
            {
                return;
            }

            VideoPlayer player = _layers[_front].Player;
            UpdateIntroSpeed(player);

            // 한 번만 재생하는 영상은 끝나기 직전(섞는 시간만큼 앞)에 알린다. 그래야 마지막 장면이 굳지 않고 바로 이어진다
            if (_wantedFinished != null && player.isPlaying && player.clip != null && player.time >= player.clip.length - (_wantedEdgeSeconds > 0f ? EdgeHandoffRemainSeconds : _fadeSeconds + HandoffLeadSeconds))
            {
                Finish();
            }
        }

        // 앞부분(기본 표정 -> 액션 시작)은 배속으로 넘기고, 구간 끝에서 1배속으로 풀어 액션을 제 속도로 보여 준다
        private void UpdateIntroSpeed(VideoPlayer player)
        {
            if (_wantedLoop || !player.isPlaying)
            {
                return;
            }

            float time = (float)player.time;
            float speed = 1f;

            if (_wantedIntroEnd > 0f)
            {
                float rampStart = Mathf.Max(0f, _wantedIntroEnd - IntroRampSeconds);
                if (time >= _wantedIntroEnd)
                {
                    speed = 1f;
                }
                else if (time <= rampStart)
                {
                    speed = _wantedIntroSpeed;
                }
                else
                {
                    speed = Mathf.Lerp(_wantedIntroSpeed, 1f, Mathf.InverseLerp(rampStart, _wantedIntroEnd, time));
                }
            }

            // 영상 처음과 끝은 느리게 흘려서, 영상이 바뀔 때 움직임이 휙 바뀌지 않게 한다
            if (_wantedEdgeSeconds > 0f && player.clip != null)
            {
                float length = (float)player.clip.length;
                float fromStart = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(time / _wantedEdgeSeconds));
                float fromEnd = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((length - time) / _wantedEdgeSeconds));
                speed *= Mathf.Lerp(_wantedEdgeSpeed, 1f, Mathf.Min(fromStart, fromEnd));
            }

            if (!Mathf.Approximately(player.playbackSpeed, speed))
            {
                player.playbackSpeed = speed;
            }
        }

        // 영상을 반복해서 튼다. 이미 같은 영상을 반복 중이면 아무 일도 하지 않는다.
        public void PlayLoop(VideoClip clip, float fadeSeconds = -1f)
        {
            if (clip == null)
            {
                return;
            }

            if (_wantedClip == clip && _wantedLoop && isActiveAndEnabled)
            {
                return;
            }

            _wantedEdgeSeconds = 0f;
            Request(clip, true, null, fadeSeconds, 0f, 1f);
        }

        // 영상을 한 번 튼다. 끝나기 직전에 onFinished를 부른다. 콜백이 없으면 마지막 장면에서 멈춘다.
        // introSeconds > 0이면 영상 앞 introSeconds초(영상 시간 기준)를 introSpeed배속으로 넘기고 그 지점에서 1배속으로 푼다.
        public void PlayOnce(VideoClip clip, Action onFinished = null, float fadeSeconds = -1f, float introSeconds = 0f, float introSpeed = 1f, float edgeSlowSeconds = 0f, float edgeSpeed = 1f)
        {
            if (clip == null)
            {
                return;
            }

            _wantedEdgeSeconds = Mathf.Max(0f, edgeSlowSeconds);
            _wantedEdgeSpeed = Mathf.Clamp(edgeSpeed, 0.1f, 1f);
            Request(clip, false, onFinished, fadeSeconds, introSeconds, introSpeed);
        }

        private void Request(VideoClip clip, bool loop, Action onFinished, float fadeSeconds, float introSeconds, float introSpeed)
        {
            _wantedClip = clip;
            _wantedLoop = loop;
            _wantedFinished = onFinished;
            _wantedIntroEnd = introSeconds;
            _wantedIntroSpeed = Mathf.Max(1f, introSpeed);

            // 꺼져 있으면 OnEnable에서 이어서 튼다
            if (!isActiveAndEnabled)
            {
                return;
            }

            Begin(clip, loop, fadeSeconds < 0f ? _fadeSeconds : fadeSeconds);
        }

        private void Begin(VideoClip clip, bool loop, float fade)
        {
            if (_layers[0] == null)
            {
                BuildLayers();
            }

            _request++;

            if (_transition != null)
            {
                StopCoroutine(_transition);
                _transition = null;
                SettleFade();
            }

            int next = _front == 0 ? 1 : 0;
            _transition = StartCoroutine(Transition(_request, next, _front, clip, loop, fade));
        }

        // 섞는 도중에 새 요청이 오면 보이던 쪽을 완전히 보이게 하고 나머지는 치운다
        private void SettleFade()
        {
            for (int i = 0; i < LayerCount; i++)
            {
                if (i != _front)
                {
                    HideLayer(i);
                }
            }

            if (_front >= 0)
            {
                SetMix(_front, -1, 1f, 1f);
            }
        }

        private IEnumerator Transition(int request, int next, int previous, VideoClip clip, bool loop, float fade)
        {
            VideoPlayer player = _layers[next].Player;

            // 같은 영상이 이미 준비되어 있으면 다시 멈췄다 준비하지 않고 그대로 쓴다
            bool preloaded = player.clip == clip && player.isPrepared && !player.isPlaying;

            if (!preloaded)
            {
                player.Stop();
                player.clip = clip;
            }

            player.isLooping = loop;
            player.playbackSpeed = loop ? 1f : (_wantedEdgeSeconds > 0f ? _wantedEdgeSpeed : (_wantedIntroEnd > 0f ? _wantedIntroSpeed : 1f));

            if (!preloaded)
            {
                player.Prepare();
            }

            float waited = 0f;
            while (!player.isPrepared)
            {
                waited += Mathf.Min(Time.unscaledDeltaTime, MaxWaitStep);
                if (waited > PrepareTimeout)
                {
                    Debug.LogWarning($"프로필 영상 준비가 {PrepareTimeout}초 안에 끝나지 않았습니다: {clip.name}", this);
                    _transition = null;

                    yield break;
                }

                yield return null;
            }

            player.Play();

            // 첫 장면이 텍스처에 그려질 때까지 기다린다 (그려지기 전에 섞으면 검은 화면이 비친다)
            waited = 0f;
            while (player.frame < 1 && waited < FirstFrameTimeout)
            {
                waited += Time.unscaledDeltaTime;

                yield return null;
            }

            _front = next;
            _shownRequest = request;

            if (previous < 0)
            {
                // 앞선 영상이 없으면(처음 켜질 때) 투명에서 서서히 나타난다
                if (fade <= 0f)
                {
                    SetMix(next, -1, 1f, 1f);
                }
                else
                {
                    SetMix(next, -1, 1f, 0f);

                    for (float t = 0f; t < fade; t += Time.unscaledDeltaTime)
                    {
                        SetMix(next, -1, 1f, Mathf.SmoothStep(0f, 1f, t / fade));

                        yield return null;
                    }

                    SetMix(next, -1, 1f, 1f);
                }
            }
            else
            {
                // 이전 영상에서 새 영상으로 색과 투명도를 같이 섞는다
                SetMix(next, previous, 0f, 1f);

                for (float t = 0f; t < fade; t += Time.unscaledDeltaTime)
                {
                    SetMix(next, previous, Mathf.SmoothStep(0f, 1f, t / fade), 1f);

                    yield return null;
                }

                SetMix(next, -1, 1f, 1f);
                HideLayer(previous);
            }

            _transition = null;
            PrepareReturnClip();
        }

        // 비어 있는 층에 돌아갈 바탕 영상을 미리 준비해 둔다 (이미 그 영상을 보여 주는 중이면 필요 없다)
        private void PrepareReturnClip()
        {
            if (_returnClip == null || _front < 0 || (_wantedClip == _returnClip && _wantedLoop))
            {
                return;
            }

            VideoPlayer spare = _layers[_front == 0 ? 1 : 0].Player;

            if (spare.isPlaying)
            {
                return;
            }

            if (spare.clip != _returnClip)
            {
                spare.Stop();
                spare.clip = _returnClip;
            }

            if (!spare.isPrepared)
            {
                spare.Prepare();
            }
        }

        private void Finish()
        {
            Action callback = _wantedFinished;
            _wantedFinished = null;
            callback?.Invoke();
        }

        private void HandleLoopPoint(int index)
        {
            if (index == _front && _shownRequest == _request)
            {
                Finish();
            }
        }

        private void HideLayer(int index)
        {
            Layer layer = _layers[index];
            if (layer == null)
            {
                return;
            }

            layer.Player.Stop();
        }

        private void BuildLayers()
        {
            int height = _textureHeight > 0 ? _textureHeight : _textureSize;

            for (int i = 0; i < LayerCount; i++)
            {
                if (_layers[i] != null)
                {
                    continue;
                }

                // 칸이 영상보다 훨씬 작아서(960 -> 약 134) 밉맵과 삼선형 필터가 없으면 줄일 때 뭉개지고 일렁인다
                RenderTexture texture = CreateTexture($"ProfileVideo{i}", height);

                // 영상을 받는 층. 화면에 직접 그리지 않고 아래 섞기에만 쓴다
                var layerObject = new GameObject($"VideoLayer{i}", typeof(VideoPlayer))
                {
                    layer = gameObject.layer,
                };
                layerObject.transform.SetParent(transform, false);

                var player = layerObject.GetComponent<VideoPlayer>();
                player.playOnAwake = false;
                player.source = VideoSource.VideoClip;
                player.renderMode = VideoRenderMode.RenderTexture;
                player.targetTexture = texture;
                player.audioOutputMode = VideoAudioOutputMode.None;
                player.aspectRatio = VideoAspectRatio.Stretch;
                player.skipOnDrop = true;

                // 실제 시간 기준으로 흐른다. 기본값(DSP 시간)은 일시정지(timeScale 0, 소리 멈춤) 중에 영상이 멈출 수 있다
                player.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
                player.isLooping = false;

                int index = i;
                player.loopPointReached += finishedPlayer => HandleLoopPoint(index);

                _layers[i] = new Layer { Player = player, Texture = texture };
            }

            if (_display != null)
            {
                return;
            }

            // 두 층을 섞어 담는 텍스처와, 그것만 화면에 그리는 이미지
            _mixTexture = CreateTexture("ProfileVideoMix", height);

            Material source = _material;
            if (source == null)
            {
                Shader shader = Shader.Find("UI/ChromaKeyVideo");
                source = shader != null ? new Material(shader) : null;
            }

            if (source != null)
            {
                _blendMaterial = new Material(source);
                _blendMaterial.SetTexture("_TexB", _layers[1].Texture);
                _blendMaterial.SetFloat("_Blend", 0f);
            }
            else
            {
                Debug.LogWarning("UI/ChromaKeyVideo 셰이더를 찾지 못해 프로필 영상을 그릴 수 없습니다.", this);
            }

            var displayObject = new GameObject("VideoDisplay", typeof(RectTransform), typeof(RawImage))
            {
                layer = gameObject.layer,
            };

            var rect = (RectTransform)displayObject.transform;
            rect.SetParent(transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.localScale = new Vector3(_zoom, _zoom, 1f);
            rect.anchoredPosition = new Vector2(_offset.x * rect.rect.width, _offset.y * rect.rect.height);

            _display = displayObject.GetComponent<RawImage>();
            _display.texture = _mixTexture;
            _display.raycastTarget = false;
            _display.color = new Color(1f, 1f, 1f, 0f);
        }

        private RenderTexture CreateTexture(string textureName, int height)
        {
            var descriptor = new RenderTextureDescriptor(_textureSize, height, RenderTextureFormat.ARGB32, 0)
            {
                useMipMap = true,
                autoGenerateMips = true,
            };
            var texture = new RenderTexture(descriptor)
            {
                name = textureName,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4,
            };
            texture.Create();

            return texture;
        }
    }
}
