using UnityEngine;

// 몸에 붙는 경로 이펙트(FollowBody)를 돌진이 실제로 끝날 때까지 조금 더 B에 붙여 둔다
// 경로 이펙트는 조각의 Path.At에서 떼어지는데, 그 뒤에도 B가 아직 돌진 중이면 이펙트가 먼저 끊겨 보인다
//   1. 붙을 때(Awake) B 몸과 붙은 자리(몸 기준 위치)를 기억한다
//   2. 떼어진 뒤 LingerTime 동안: 계속 B를 따라가며 파티클을 다시 내보낸다 (돌진 끝까지 이어지게)
//   3. 그 뒤: 파티클을 새로 내보내지 않고, 이미 나온 것만 수명대로 사라지게 둔다 (여운)
// 경로 이펙트의 Lifetime은 LingerTime + 파티클 수명보다 길게 둔다
public class PlayerBPathEffectLinger : MonoBehaviour
{
    [Tooltip("떼어진 뒤에도 B를 따라가며 계속 내보내는 시간(초). 돌진이 끝날 때까지")]
    [SerializeField, Min(0f)] private float _lingerTime = 0.15f;

    private ParticleSystem[] _systems;
    private Transform _body;
    private Vector3 _localPosition; // B 몸 기준 붙은 자리
    private float _detachedTime;
    private bool _detached;
    private bool _stopped;

    // --------------------- Unity 함수 -------------------------------------------------

    private void Awake()
    {
        _body = transform.parent;
        _systems = GetComponentsInChildren<ParticleSystem>();

        if (_body != null) _localPosition = transform.localPosition;
    }

    private void LateUpdate()
    {
        if (_stopped || _body == null) return;

        if (!_detached)
        {
            if (transform.parent == _body) return;

            // 경로 이펙트가 떼어 내며 파티클을 멈췄다 → 다시 내보낸다
            _detached = true;
            SetEmitting(true);
        }

        _detachedTime += Time.unscaledDeltaTime;

        if (_detachedTime >= _lingerTime)
        {
            _stopped = true;
            SetEmitting(false);
            return;
        }

        transform.SetPositionAndRotation(_body.TransformPoint(_localPosition), _body.rotation);
    }

    // --------------------- 내부 처리 ---------------------------------------------------

    private void SetEmitting(bool on)
    {
        for (int i = 0; i < _systems.Length; i++)
        {
            if (on) _systems[i].Play(false);
            else _systems[i].Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }
    }
}
