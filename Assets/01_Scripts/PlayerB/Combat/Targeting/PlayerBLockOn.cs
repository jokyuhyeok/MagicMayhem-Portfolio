using System;
using UnityEngine;

// 휠 클릭 적 고정 (A의 PlayerATarget과 같은 규칙을 B 코드로)
// 고정은 사용권을 가진 행동이 아니라 "누구를 노리는가" 상태라서 PlayerBActionOwner에는 넣지 않는다
//
// 고정: 휠 클릭. 획득 거리 안 + 카메라 시야 안의 적 중 화면 중앙에 가깝고 가까운 적
//       시야 안에 없으면 근처 고정 거리 안에서 가장 가까운 적 (화면 밖·뒤쪽 포함)
// 해제: 휠 재클릭, 사망·타겟 불가, 해제 거리 밖 (B는 근접이라 A의 카메라 45도 이탈 해제는 쓰지 않는다)
// 다시 고정: 대상이 잠깐 숨어서(IHideableTarget) 풀렸으면, 다른 대상을 고정하지 않은 한 나타나는 순간 다시 고정한다
// 벽 뒤로 가도 풀리지 않는다 (피해만 벽이 막는다)
// 읽는 쪽: 표식(PlayerBLockOnMarker), 카메라(PlayerBLook), 공격·스킬의 대상 고르기
[DefaultExecutionOrder(PlayerBExecutionOrder.LockOn)]
public class PlayerBLockOn : MonoBehaviour
{
    private const float DistanceWeight = 0.5f; // 후보 점수에서 거리가 차지하는 비중 (A와 같은 값)

    [Header("References")]
    [SerializeField] private PlayerBInputHandler _inputHandler;
    [Tooltip("화면 중앙 판단에 쓰는 카메라. 비우면 Main Camera")]
    [SerializeField] private Camera _viewCamera;

    public ITargetable Current { get; private set; }
    public bool HasTarget => Current != null;

    private ITargetable _hiddenTarget; // 숨어서(IHideableTarget) 고정이 풀린 대상. 나타나면 다시 고정한다

    // 고정 대상이 바뀔 때 (새 대상, 풀리면 null)
    public event Action<ITargetable> Changed;

    // --------------------- Unity 함수 -------------------------------------------------

    private void Awake()
    {
        if (_inputHandler == null) _inputHandler = GetComponent<PlayerBInputHandler>();
        if (_viewCamera == null) _viewCamera = Camera.main;

        if (_inputHandler == null)
        {
            Debug.LogError("PlayerBLockOn에 PlayerBInputHandler를 연결해주세요.", this);
            enabled = false;
            return;
        }

        if (_viewCamera == null)
        {
            Debug.LogWarning("PlayerBLockOn에 카메라가 없어 적을 고정할 수 없습니다.", this);
        }
    }

    private void OnEnable()
    {
        if (_inputHandler != null)
        {
            _inputHandler.LockOnPressed += HandleLockOnPressed;
        }
    }

    private void OnDisable()
    {
        if (_inputHandler != null)
        {
            _inputHandler.LockOnPressed -= HandleLockOnPressed;
        }

        Clear();
        _hiddenTarget = null;
    }

    // 매 프레임 고정 대상이 아직 유효한지 본다 (사망, 해제 거리)
    // 숨어서 풀린 대상은 기억해 두고, 다른 대상을 고정하지 않았으면 나타나는 순간 다시 고정한다
    private void Update()
    {
        if (Current == null)
        {
            TryRelockHiddenTarget();
            return;
        }

        if (IsStillValid(Current)) return;

        ITargetable lost = Current;
        Clear();

        if (IsHiddenTarget(lost)) _hiddenTarget = lost;
    }

    // --------------------- 다른 스크립트가 부르는 함수 --------------------------------

    // 다른 캐릭터가 고정하던 대상을 그대로 이어받는다 (교체 작업에서 연결)
    public void Lock(ITargetable target)
    {
        if (!PlayerBTargetFinder.IsValid(target)) return;
        if (Current == target) return;

        SetTarget(target);
    }

    public void Clear()
    {
        if (Current == null) return;

        SetTarget(null);
    }

    // --------------------- 내부 처리 ---------------------------------------------------

    // 휠 클릭: 고정 중이면 풀고, 아니면 잡는다
    private void HandleLockOnPressed()
    {
        if (HasTarget)
        {
            Clear();
            return;
        }

        ITargetable best = FindBestCandidate() ?? FindNearbyCandidate();

        if (best == null) return;

        SetTarget(best);
        AudioManager.Play(SoundKey.PlayerALockOn); // 직접 잡을 때만 A와 같은 락온 소리 (교체로 이어받거나 다시 보일 때는 소리 없음)
    }

    private void SetTarget(ITargetable next)
    {
        // 다른 대상을 고정했으면 숨어서 풀린 대상은 다시 고정하지 않는다. 화면 UI 락온 표식이 없으면 만든다
        if (next != null)
        {
            _hiddenTarget = null;
            UI.LockOnMarkerView.Ensure();
        }

        Current = next;
        Changed?.Invoke(next);
    }

    // 숨어서 풀린 대상이 다시 나타나 고정할 수 있으면 다시 고정한다. 사라졌거나 숨김이 아닌 이유로 못 잡게 되면 잊는다
    private void TryRelockHiddenTarget()
    {
        if (_hiddenTarget == null) return;

        if (_hiddenTarget is UnityEngine.Object unityObject && unityObject == null)
        {
            _hiddenTarget = null;
            return;
        }

        if (IsHiddenTarget(_hiddenTarget)) return;

        ITargetable target = _hiddenTarget;
        _hiddenTarget = null;

        if (IsStillValid(target)) SetTarget(target);
    }

    private static bool IsHiddenTarget(ITargetable target)
    {
        return target is IHideableTarget hideable && hideable.IsHidden;
    }

    // 살아 있고 해제 거리 안인가 (A와 같이 3D 거리)
    private bool IsStillValid(ITargetable target)
    {
        if (!PlayerBTargetFinder.IsValid(target)) return false;

        float release = PlayerBStat.Targeting.ReleaseRange;
        return (target.AimPosition - transform.position).sqrMagnitude <= release * release;
    }

    // 시야와 상관없이 근처 고정 거리 안에서 가장 가까운 적. 없으면 null (A와 같이 3D 거리)
    private ITargetable FindNearbyCandidate()
    {
        float range = PlayerBStat.Targeting.NearbyRange;
        float nearestSqr = range * range;
        ITargetable nearest = null;

        var targets = TargetRegistry.All;

        for (int i = 0; i < targets.Count; i++)
        {
            ITargetable candidate = targets[i];

            if (!PlayerBTargetFinder.IsValid(candidate)) continue;

            float sqrDistance = (candidate.AimPosition - transform.position).sqrMagnitude;

            if (sqrDistance <= nearestSqr)
            {
                nearestSqr = sqrDistance;
                nearest = candidate;
            }
        }

        return nearest;
    }

    // 후보 점수 = 화면 중앙에서 떨어진 정도 + 거리 비율 x 0.5. 가장 작은 후보를 고른다
    // 1. 획득 거리 밖이면 제외
    // 2. 카메라 뒤쪽이거나 화면 가장자리 여백 밖이면 제외
    private ITargetable FindBestCandidate()
    {
        if (_viewCamera == null) return null;

        float range = PlayerBStat.Targeting.AcquireRange;
        float rangeSqr = range * range;
        float margin = PlayerBStat.Targeting.ViewMargin;

        ITargetable best = null;
        float bestScore = float.MaxValue;

        // foreach 대신 for: 인터페이스 목록을 foreach로 돌면 매번 메모리가 새로 잡힌다
        var targets = TargetRegistry.All;

        for (int i = 0; i < targets.Count; i++)
        {
            ITargetable candidate = targets[i];

            if (!PlayerBTargetFinder.IsValid(candidate)) continue;

            Vector3 aim = candidate.AimPosition;
            float sqrDistance = (aim - transform.position).sqrMagnitude;

            if (sqrDistance > rangeSqr) continue;

            Vector3 viewport = _viewCamera.WorldToViewportPoint(aim);

            bool outOfView = viewport.z <= 0f
                || viewport.x < margin || viewport.x > 1f - margin
                || viewport.y < margin || viewport.y > 1f - margin;

            if (outOfView) continue;

            float centerDistance = new Vector2(viewport.x - 0.5f, viewport.y - 0.5f).magnitude;
            float score = centerDistance + Mathf.Sqrt(sqrDistance) / range * DistanceWeight;

            if (score < bestScore)
            {
                bestScore = score;
                best = candidate;
            }
        }

        return best;
    }
}
