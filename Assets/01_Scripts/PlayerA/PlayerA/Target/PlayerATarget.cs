using System;
using UnityEngine;

// 타겟 상태를 가진다: 후보를 고르고(TryAcquire), 락온을 유지/해제한다.
// "어느 방향을 향할지"는 모르고, 현재 타겟이 누구인지만 알려 준다 (방향 결정은 이후 PlayerAAim이 맡는다).
// 락온은 소유권을 가진 행동이 아니라 상태이므로 PlayerAState.ActionState에는 넣지 않는다.
//
//   획득: 휠클릭(타겟팅만) 또는 좌클릭 공격(PlayerAAttack이 TryAcquire 호출)
//   수동 락온: 휠클릭으로 직접 잡은 락온만 IsManualLock이 켜진다 (카메라가 타겟을 따라가는 기준. PlayerALook이 읽는다).
//             공격이나 스킬이 자동으로 잡은 락온, 캐릭터 교체로 이어받은 락온은 해당하지 않는다
//   후보: 획득 거리 안 + 카메라 시야 안. 화면 중앙에 가깝고 가까운 쪽이 우선
//   근처 후보: 휠클릭 때 시야 안 후보도 지금 타겟도 없으면, 근처 락온 거리 안에서 가장 가까운 대상 (화면 밖·뒤쪽 포함)
//   해제: 수동 락온 중 휠클릭, 타겟이 사라짐/타겟팅 불가, 해제 거리 밖 (자동 락온 중 휠클릭은 수동 락온으로 바꾼다)
//   다시 잡기: 타겟이 잠깐 숨어서(IHideableTarget) 풀렸으면, 다른 타겟을 잡지 않은 한 나타나는 순간 다시 락온한다
[DefaultExecutionOrder(PlayerAExecutionOrder.Target)]
public class PlayerATarget : MonoBehaviour
{
    // 후보 점수에서 거리가 차지하는 비중 (0이면 화면 중앙 거리만 본다)
    private const float DistanceWeight = 0.5f;

    [Header("References")]
    [SerializeField] private PlayerInputHandler _inputHandler;
    [Tooltip("시점 카메라. 타겟 후보 고르기, 총의 카메라 조준점, 카메라 기준 연출이 모두 이 하나를 쓴다")]
    [SerializeField] private Camera _viewCamera;

    public ITargetable Current { get; private set; }
    public bool HasTarget => Current != null;

    // 지금 타겟을 휠클릭으로 직접 잡았는지. 자동으로 잡힌 락온이거나 타겟이 없으면 false
    public bool IsManualLock { get; private set; }

    // 지금 타겟을 잡은 시각(실제 시간). 숨었다 나타나 다시 잡은 경우도 새로 잡은 것으로 본다
    public float LockedAt { get; private set; }

    // 시점 카메라. 다른 컴포넌트(PlayerAAim 등)가 같은 카메라를 쓰도록 여기서만 연결한다
    public Camera ViewCamera => _viewCamera;

    // 현재 타겟의 조준 위치 (타겟이 없으면 zero)
    public Vector3 CurrentAimPosition => Current != null ? Current.AimPosition : Vector3.zero;

    // 카메라가 보는 중심선과 현재 타겟 사이의 각도(도). 화면 중앙에서 얼마나 벗어났는지의 척도다.
    // 타겟이나 카메라가 없으면 false
    public bool TryGetAngleFromCameraCenter(out float angle)
    {
        angle = 0f;

        if (Current == null)
            return false;

        if (_viewCamera == null)
            return false;

        Transform cam = _viewCamera.transform;
        Vector3 toTarget = Current.AimPosition - cam.position;

        if (toTarget.sqrMagnitude < 0.0001f)
            return false;

        angle = Vector3.Angle(cam.forward, toTarget);
        return true;
    }

    // 타겟이 바뀔 때 (새 타겟, 해제되면 null)
    public event Action<ITargetable> TargetChanged;

    // 숨어서(IHideableTarget) 락온이 풀린 타겟과 그때 수동 락온이었는지. 나타나면 다시 잡는다
    private ITargetable _hiddenTarget;
    private bool _hiddenTargetWasManual;

    private void Awake()
    {
        if (_viewCamera == null)
            Debug.LogWarning("PlayerATarget에 카메라가 연결되지 않아 타겟을 잡을 수 없고, 총의 카메라 조준점과 카메라 기준 연출도 꺼집니다.", this);

        if (_inputHandler == null)
        {
            Debug.LogError("PlayerATarget에 PlayerInputHandler를 연결해주세요.", this);
            enabled = false;
        }
    }

    private void OnEnable()
    {
        if (_inputHandler != null)
            _inputHandler.TargetPressed += OnTargetPressed;
    }

    private void OnDisable()
    {
        if (_inputHandler != null)
            _inputHandler.TargetPressed -= OnTargetPressed;

        Clear();
        _hiddenTarget = null;
    }

    private void Update()
    {
        if (Current == null)
        {
            TryRelockHiddenTarget();
            return;
        }

        if (!IsStillValid(Current))
        {
            // 숨어서 풀린 타겟은 기억해 두고 나타나면 다시 잡는다 (수동 락온이었는지도 함께)
            ITargetable lost = Current;
            bool wasManual = IsManualLock;
            Clear();

            if (IsHiddenTarget(lost))
            {
                _hiddenTarget = lost;
                _hiddenTargetWasManual = wasManual;
            }
        }
    }

    // 숨어서 풀린 타겟이 다시 나타나 잡을 수 있게 되면 다시 락온한다. 사라지거나 숨김이 아닌 이유로 못 잡게 되면 잊는다
    private void TryRelockHiddenTarget()
    {
        if (_hiddenTarget == null)
            return;

        if (_hiddenTarget is UnityEngine.Object unityObject && unityObject == null)
        {
            _hiddenTarget = null;
            return;
        }

        if (IsHiddenTarget(_hiddenTarget))
            return;

        ITargetable target = _hiddenTarget;
        bool manual = _hiddenTargetWasManual;
        _hiddenTarget = null;

        if (IsStillValid(target))
            SetTarget(target, manual);
    }

    private static bool IsHiddenTarget(ITargetable target)
    {
        return target is IHideableTarget hideable && hideable.IsHidden;
    }

    // 휠클릭: 수동 락온 중이면 해제하고, 아니면 화면 중앙에 가장 가까운 후보를 수동 락온으로 잡는다.
    // 자동 락온(공격이 잡았거나 캐릭터 교체로 이어받은 락온) 중이면 해제하지 않고 수동 락온으로 바꾼다
    // (후보가 시야에 없으면 지금 타겟을 그대로 수동 락온한다)
    // 시야 안 후보도 지금 타겟도 없으면 근처의 가장 가까운 대상을 잡는다 (카메라가 따라 돌아간다)
    private void OnTargetPressed()
    {
        if (HasTarget && IsManualLock)
        {
            Clear();
            return;
        }

        ITargetable best = FindBestCandidate() ?? Current ?? FindNearbyCandidate();

        if (best != null)
            SetTarget(best, true);
    }

    // 사거리 안, 카메라 시야 안의 가장 좋은 후보를 타겟으로 잡는다. 못 잡으면 false.
    // 이미 타겟이 있으면 그대로 두고 true
    public bool TryAcquire()
    {
        if (HasTarget)
            return true;

        ITargetable best = FindBestCandidate();

        if (best == null)
            return false;

        SetTarget(best);
        return true;
    }

    // 다른 캐릭터가 잡고 있던 타겟을 그대로 락온한다 (캐릭터 교체 때 타겟팅을 이어받는다)
    public void Lock(ITargetable target)
    {
        if (target != null && Current != target)
            SetTarget(target);
    }

    public void Clear()
    {
        if (Current == null)
            return;

        SetTarget(null);
    }

    // manual은 휠클릭으로 직접 잡은 락온인지 (타겟을 풀 때는 항상 꺼진다)
    private void SetTarget(ITargetable next, bool manual = false)
    {
        // 다른 타겟을 잡았으면 숨어서 풀린 타겟은 다시 잡지 않는다. 화면 UI 락온 표식이 없으면 만든다
        if (next != null)
        {
            _hiddenTarget = null;
            UI.LockOnMarkerView.Ensure();

            // 새로 잡았거나 다른 타겟으로 바뀐 시각 (카메라가 따라잡기 전의 화면 이탈 해제를 잠깐 막는 데 쓴다)
            if (!ReferenceEquals(next, Current))
                LockedAt = Time.unscaledTime;
        }

        Current = next;
        IsManualLock = next != null && manual;
        TargetChanged?.Invoke(next);
    }

    private bool IsStillValid(ITargetable target)
    {
        // 파괴된 오브젝트가 남아 있을 수 있으므로 UnityEngine.Object 비교를 먼저 한다
        if (target is UnityEngine.Object unityObject && unityObject == null)
            return false;

        if (!target.IsTargetable)
            return false;

        float release = PlayerAStat.Targeting.ReleaseRange;
        return (target.AimPosition - transform.position).sqrMagnitude <= release * release;
    }

    // 락온 중에 화면 중앙 근처의 다른 적을 보고 있으면 그 적으로 타겟을 바꾼다.
    // 중앙 전환 반경 안에 있고, 현재 타겟보다 화면 중앙에 더 가까운 후보만 대상이다. 바꿨으면 true
    public bool TrySwitchToCenter()
    {
        if (!HasTarget)
            return false;

        float currentCenter = GetCenterDistance(Current.AimPosition);

        ITargetable best = FindBestCandidate(Current, PlayerAStat.Targeting.SwitchRadius, currentCenter);

        if (best == null)
            return false;

        // 수동 락온 중에 바꾼 타겟은 수동 락온을 이어 간다
        SetTarget(best, IsManualLock);
        return true;
    }

    // 화면 중앙에서 떨어진 정도(뷰포트 거리). 화면 뒤쪽이거나 카메라가 없으면 무한대
    private float GetCenterDistance(Vector3 worldPosition)
    {
        if (_viewCamera == null)
            return float.MaxValue;

        Vector3 viewport = _viewCamera.WorldToViewportPoint(worldPosition);

        if (viewport.z <= 0f)
            return float.MaxValue;

        return new Vector2(viewport.x - 0.5f, viewport.y - 0.5f).magnitude;
    }

    // 시야와 상관없이 근처 락온 거리 안에서 가장 가까운 대상. 없으면 null.
    // 휠클릭에만 쓴다 (공격의 자동 락온은 화면 밖 대상을 잡으면 바로 오토에임 이탈로 풀린다)
    private ITargetable FindNearbyCandidate()
    {
        float range = PlayerAStat.Targeting.NearbyRange;
        float nearestSqr = range * range;
        ITargetable nearest = null;

        var all = TargetRegistry.All;

        for (int i = 0; i < all.Count; i++)
        {
            ITargetable candidate = all[i];

            if (!candidate.IsTargetable)
                continue;

            float sqrDistance = (candidate.AimPosition - transform.position).sqrMagnitude;

            if (sqrDistance <= nearestSqr)
            {
                nearestSqr = sqrDistance;
                nearest = candidate;
            }
        }

        return nearest;
    }

    private ITargetable FindBestCandidate()
    {
        return FindBestCandidate(null, float.MaxValue, float.MaxValue);
    }

    // exclude는 후보에서 뺀다. maxCenterDistance 안에 있고 beatCenterDistance보다 중앙에 가까운 후보만 인정한다
    private ITargetable FindBestCandidate(ITargetable exclude, float maxCenterDistance, float beatCenterDistance)
    {
        if (_viewCamera == null)
            return null;

        float range = PlayerAStat.Targeting.AcquireRange;
        float rangeSqr = range * range;
        float margin = PlayerAStat.Targeting.ViewMargin;

        ITargetable best = null;
        float bestScore = float.MaxValue;

        var all = TargetRegistry.All;

        for (int i = 0; i < all.Count; i++)
        {
            ITargetable candidate = all[i];

            if (candidate == exclude || !candidate.IsTargetable)
                continue;

            Vector3 aim = candidate.AimPosition;
            float sqrDistance = (aim - transform.position).sqrMagnitude;

            if (sqrDistance > rangeSqr)
                continue;

            // 카메라 시야: 화면 앞쪽(z > 0)이고 가장자리 여백 안쪽
            Vector3 viewport = _viewCamera.WorldToViewportPoint(aim);

            if (viewport.z <= 0f
                || viewport.x < margin || viewport.x > 1f - margin
                || viewport.y < margin || viewport.y > 1f - margin)
                continue;

            float centerDistance = new Vector2(viewport.x - 0.5f, viewport.y - 0.5f).magnitude;

            if (centerDistance > maxCenterDistance || centerDistance >= beatCenterDistance)
                continue;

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
