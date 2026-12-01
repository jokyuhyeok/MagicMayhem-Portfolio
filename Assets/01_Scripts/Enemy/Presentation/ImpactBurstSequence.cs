using System;
using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 화면 전체 임팩트(ImpactBurstEffect)와 폭발에 버티는 카메라를 곡선대로 약 3초 재생하는 묶음.
    /// 깜빡이는 빗살 → 흑백 위 빗살 → 하얗게 날아감(ease out) → 원래 화면으로 돌아옴. 카메라는 한 번 튕긴 뒤 점점 밀려나며 거세게 떨린다.
    /// 연출 컴포넌트가 필드로 들고 Play로 시작하고 매 프레임 Tick을 부른다. 시간은 히트스톱 중에도 멈추지 않도록 실제 시간으로 센다.
    /// </summary>
    [Serializable]
    public class ImpactBurstSequence
    {
        [SerializeField] private bool _enabled = true;
        // 빛줄기 본색과 가장자리에 갈라져 나오는 색
        [SerializeField] private Color _color;
        [SerializeField] private Color _fringe;
        // 방사 중심을 바닥에서 올리는 높이(m). 바닥이 아니라 폭발이 솟는 면에서 빛줄기가 뻗게 한다
        [SerializeField, Min(0f)] private float _centerHeight = 2.5f;
        // 폭발 중심에서 이 거리(m) 안의 바닥이 아닌 물체는 빛을 가려 빛줄기가 그 자리에서 끊기게 한다
        [SerializeField, Min(0f)] private float _silhouetteRadius = 6f;
        // 보호막 테두리를 감싸는 띠의 기본 폭(m). 둘레마다 노이즈로 굵기와 끊김이 달라진다 (0이면 보호막은 가리지 않음)
        [SerializeField, Min(0f)] private float _shieldRim = 0.2f;
        // 시작 뒤 시간(초, 실제 시간)에 따른 값. 빗살 구간은 키마다 다음 키까지 값을 유지해 약 1/24초 단위로 밝음·어두움이 번갈아 깜빡인다.
        // 0~0.42초: 암전(충돌 고리만) → 섬광·빗살과 검은 바탕 빗살이 세 번 번갈아 → 가장 큰 빗살을 잠시 붙잡음 → 글리치 → 암전.
        // 0.46~2.6초: 대비 높은 흑백 장면 위로 빗살이 비친다. 1.2초부터는 흰색이 차오르고(처음에 빠르고 끝으로 갈수록 느려지는 ease out),
        // 빗살은 흰 바탕 위에서도 남았다가 화면이 다 하얘질 무렵 사라진다. 2.65~3초: 흰 화면에서 원래 화면으로 돌아온다
        [SerializeField]
        private AnimationCurve _strength = LinearFrom(0.458f, SteppedCurve(
            0f, 0f, 0.042f, 0.7f, 0.083f, 0.8f, 0.125f, 0.6f, 0.167f, 0.9f, 0.208f, 0.7f, 0.25f, 1f, 0.375f, 0.8f, 0.417f, 0f,
            0.458f, 0.7f, 1.6f, 0.65f, 2.2f, 0.45f, 2.6f, 0f, 3f, 0f));
        [SerializeField]
        private AnimationCurve _flash = SteppedCurve(
            0f, 0f, 0.042f, 1f, 0.083f, 0f, 0.125f, 0.9f, 0.167f, 0f, 0.208f, 0.8f, 0.25f, 0.15f, 0.375f, 0f, 3f, 0f);
        [SerializeField]
        private AnimationCurve _blackout = SteppedCurve(
            0f, 1f, 0.042f, 0f, 0.083f, 0.8f, 0.125f, 0f, 0.167f, 0.7f, 0.208f, 0f, 0.25f, 0.4f, 0.375f, 0.6f, 0.417f, 1f,
            0.458f, 0f, 3f, 0f);
        [SerializeField]
        private AnimationCurve _glitch = SteppedCurve(
            0f, 0f, 0.375f, 1f, 0.417f, 0.3f, 0.458f, 0f, 3f, 0f);
        [SerializeField]
        private AnimationCurve _mono = SteppedCurve(
            0f, 0f, 0.458f, 1f, 2.65f, 0f, 3f, 0f);
        [SerializeField] private AnimationCurve _white = WhiteOutCurve(1.2f, 2.65f, 0.35f);
        // 섬광 세기 배율. 깜빡임이 부담스러우면 낮춘다 (0이면 섬광 없음)
        [SerializeField, Range(0f, 1f)] private float _flashScale = 1f;

        [Header("Camera")]
        // 폭발에 밀려나며 버티는 카메라. 시작 순간 폭발 반대쪽으로 한 번 튕긴 뒤, FOV가 점점 넓어지며(점점 밀려남) 떨림도 점점 거세진다
        [SerializeField] private bool _camera = true;
        // 시작 순간 폭발 반대쪽으로 튕기는 세기와, 끝까지 FOV가 넓어지는 정도(도)
        [SerializeField, Min(0f)] private float _cameraKick = 0.8f;
        [SerializeField] private float _cameraPushFov = 12f;
        // FOV가 넓어지는 시간과 되돌아오는 시간(초, 실제 시간). 넓어지는 시간이 길수록 천천히 밀려난다
        [SerializeField, Min(0.01f)] private float _cameraPushIn = 2.6f;
        [SerializeField, Min(0.01f)] private float _cameraRecover = 0.5f;
        // 시작 뒤 시간(초, 실제 시간)에 따른 떨림 세기(도). 첫 충격 뒤 잠깐 가라앉았다가 끝으로 갈수록 거세진다
        [SerializeField]
        private AnimationCurve _cameraTremor = LinearFrom(0f, SteppedCurve(
            0f, 0.7f, 0.3f, 0.4f, 0.8f, 0.5f, 1.4f, 0.8f, 2f, 1.3f, 2.6f, 2.2f, 2.65f, 0f));

        private GameFeelProfile _cameraProfile;
        private bool _bursting;
        private bool _trembling;
        private float _start;
        private float _duration;
        private float _tremorDuration;
        private Vector3 _point;
        private float _groundHeight;

        public bool IsPlaying => _bursting || _trembling;

        // raysInMono가 거짓이면 흑백 구간에는 빗살 없이 흑백 장면만 보인다 (깜빡이는 빗살 구간이 끝나면 빗살 세기를 0으로 둔다).
        // mono가 거짓이면 흑백 구간 없이 깜빡이는 빗살이 끝나면 원래 색 화면으로 돌아온다. whiteOut이 거짓이면 하얗게 날아가지 않는다
        public ImpactBurstSequence(Color color, Color fringe, bool raysInMono = true, bool mono = true, bool whiteOut = true)
        {
            _color = color;
            _fringe = fringe;

            if (!mono)
                _mono = SteppedCurve(0f, 0f, 3f, 0f);

            if (!whiteOut)
                _white = SteppedCurve(0f, 0f, 3f, 0f);

            if (!raysInMono)
            {
                _strength = SteppedCurve(
                    0f, 0f, 0.042f, 0.7f, 0.083f, 0.8f, 0.125f, 0.6f, 0.167f, 0.9f, 0.208f, 0.7f, 0.25f, 1f, 0.375f, 0.8f, 0.417f, 0f, 3f, 0f);
            }
        }

        // point: 폭발 자리(수평 위치만 쓴다), groundHeight: 바닥 높이. 방사 중심은 바닥에서 정한 높이만큼 위다
        public void Play(Vector3 point, float groundHeight)
        {
            if (!_enabled)
                return;

            _point = point;
            _groundHeight = groundHeight;
            _start = Time.unscaledTime;
            PlayCamera();
            _duration = Mathf.Max(GetLastKeyTime(_strength), GetLastKeyTime(_flash), GetLastKeyTime(_blackout),
                GetLastKeyTime(_glitch), GetLastKeyTime(_mono), GetLastKeyTime(_white));

            if (_duration <= 0f)
                return;

            ImpactBurstEffect.Configure(_color, _fringe, _silhouetteRadius);
            _bursting = true;
            Apply(0f, null, 0);
        }

        // 매 프레임 부른다. shields: 빛을 가리는 보호막(중심 xyz, 반지름 w), count개만 쓴다 (없으면 null, 0)
        public void Tick(Vector4[] shields, int count)
        {
            float elapsed = Time.unscaledTime - _start;

            if (_trembling)
            {
                if (elapsed >= _tremorDuration)
                    _trembling = false;
                else
                    GameFeel.SustainShake(_cameraTremor.Evaluate(elapsed));
            }

            if (!_bursting)
                return;

            if (elapsed >= _duration)
            {
                StopScreen();
                return;
            }

            Apply(elapsed, shields, count);
        }

        public void Stop()
        {
            StopScreen();
            _trembling = false;
        }

        // 코드로 만든 게임필 프로필을 지운다. 들고 있는 컴포넌트가 사라질 때 부른다
        public void Dispose()
        {
            if (_cameraProfile != null)
                UnityEngine.Object.Destroy(_cameraProfile);
        }

        private void Apply(float elapsed, Vector4[] shields, int count)
        {
            Camera camera = Camera.main;
            Vector3 world = new Vector3(_point.x, _groundHeight + _centerHeight, _point.z);
            Vector2 center = new Vector2(0.5f, 0.5f);

            if (camera != null)
            {
                Vector3 viewport = camera.WorldToViewportPoint(world);

                if (viewport.z > 0f)
                    center = viewport;
            }

            ImpactBurstEffect.SetCenter(center, world, _groundHeight, camera);
            ImpactBurstEffect.SetShields(shields, _shieldRim > 0f && shields != null ? count : 0, _shieldRim);
            ImpactBurstEffect.Set(_strength.Evaluate(elapsed), _flash.Evaluate(elapsed) * _flashScale, _blackout.Evaluate(elapsed),
                _glitch.Evaluate(elapsed), _mono.Evaluate(elapsed), _white.Evaluate(elapsed));
        }

        private void StopScreen()
        {
            if (!_bursting)
                return;

            _bursting = false;
            ImpactBurstEffect.Clear();
        }

        // 폭발 반대쪽으로 튕기며 FOV를 넓히고(게임필 프로필을 코드로 만들어 쓴다), 떨림은 Tick에서 곡선대로 이어 넣는다
        private void PlayCamera()
        {
            if (!_camera)
                return;

            if (_cameraProfile == null)
                _cameraProfile = ScriptableObject.CreateInstance<GameFeelProfile>();

            _cameraProfile.TimeDuration = 0f;
            _cameraProfile.ShakeForce = _cameraKick;
            _cameraProfile.ShakeDuration = 0.3f;
            _cameraProfile.FovOffset = _cameraPushFov;
            _cameraProfile.FovInTime = _cameraPushIn;
            _cameraProfile.FovOutTime = _cameraRecover;

            Camera camera = Camera.main;
            Vector3 away = camera != null ? camera.transform.position - _point : Vector3.back;
            away.y = 0f;
            GameFeel.Play(_cameraProfile, away.sqrMagnitude > 0.0001f ? away.normalized : Vector3.back);

            _tremorDuration = GetLastKeyTime(_cameraTremor);
            _trembling = _tremorDuration > 0f;
        }

        private static float GetLastKeyTime(AnimationCurve curve)
        {
            return curve != null && curve.length > 0 ? curve[curve.length - 1].time : 0f;
        }

        // (시간, 값) 쌍을 받아 다음 키까지 값을 그대로 유지하는 계단 곡선을 만든다
        private static AnimationCurve SteppedCurve(params float[] timeValues)
        {
            int count = timeValues.Length / 2;
            Keyframe[] keys = new Keyframe[count];

            for (int i = 0; i < count; i++)
                keys[i] = new Keyframe(timeValues[i * 2], timeValues[i * 2 + 1], float.PositiveInfinity, float.PositiveInfinity);

            return new AnimationCurve(keys);
        }

        // from까지 0이다가 to까지 1로 오르고(처음에 빠르고 끝으로 갈수록 느려지는 ease out), back초 동안 부드럽게 0으로 돌아오는 곡선
        private static AnimationCurve WhiteOutCurve(float from, float to, float back)
        {
            float duration = Mathf.Max(0.0001f, to - from);
            return new AnimationCurve(
                new Keyframe(0f, 0f, 0f, 0f),
                new Keyframe(from, 0f, 0f, 2f / duration),
                new Keyframe(to, 1f, 0f, 0f),
                new Keyframe(to + Mathf.Max(0.01f, back), 0f, 0f, 0f));
        }

        // fromTime 이후 키 사이를 직선으로 이어 서서히 바뀌게 한다 (fromTime 키로 들어오는 쪽은 계단 그대로 둔다)
        private static AnimationCurve LinearFrom(float fromTime, AnimationCurve curve)
        {
            Keyframe[] keys = curve.keys;

            for (int i = 0; i < keys.Length - 1; i++)
            {
                if (keys[i].time < fromTime - 0.0001f)
                    continue;

                float slope = (keys[i + 1].value - keys[i].value) / Mathf.Max(0.0001f, keys[i + 1].time - keys[i].time);
                keys[i].outTangent = slope;
                keys[i + 1].inTangent = slope;
            }

            curve.keys = keys;
            return curve;
        }
    }
}
