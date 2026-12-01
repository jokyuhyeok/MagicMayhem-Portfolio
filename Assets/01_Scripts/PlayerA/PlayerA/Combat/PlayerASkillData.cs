using UnityEngine;

// 스킬 하나의 단계 목록과 쿨타임. PlayerASkill이 이 에셋을 끼워 쓴다.
// 새로 만들려면 Create > PlayerA > Skill Data. 다른 스킬로 통째로 바꾸거나 재사용할 수 있다.
[CreateAssetMenu(fileName = "SkillData", menuName = "PlayerA/Skill Data")]
public class PlayerASkillData : ScriptableObject
{
    [SerializeField]
    private SkillStep[] _steps =
    {
        new SkillStep { StateName = "Skill1" }
    };

    [Label("쿨타임(초)", "스킬이 끝난 뒤 다시 쓸 수 있을 때까지의 시간. 쿨타임 중에 누른 입력은 버린다")]
    [SerializeField] private float _cooldown = 5f;

    [Label("타겟 없을 때 거리(m)", "락온/자동 타겟이 없으면 카메라 정면 이만큼 앞의 가상 지점을 타겟처럼 삼아 시전한다")]
    [SerializeField] private float _noTargetDistance = 8f;

    [Label("반복 시작 단계", "반복할 구간의 첫 단계 번호 (0부터). 반복 횟수가 1이면 쓰지 않는다")]
    [SerializeField] private int _loopStart = 0;

    [Label("반복 시작 단계 ID", "비어 있지 않으면 번호 대신 이 ID의 단계에서 반복을 시작한다 (단계를 넣거나 빼도 어긋나지 않는다)")]
    [SerializeField] private string _loopStartId = "";

    [Label("반복 끝 단계", "반복할 구간의 마지막 단계 번호 (이 단계가 끝나면 시작 단계로 돌아간다)")]
    [SerializeField] private int _loopEnd = 0;

    [Label("반복 끝 단계 ID", "비어 있지 않으면 번호 대신 이 ID의 단계에서 반복 구간을 끝낸다")]
    [SerializeField] private string _loopEndId = "";

    [Label("반복 횟수", "구간을 총 몇 번 재생할지 (처음 한 번 포함). 1이면 반복 없음. 구간이 3단계이고 3이면 9동작")]
    [SerializeField] private int _loopCount = 1;

    [Label("첫 동작 속도", "반복 구간의 첫 동작 재생 속도 배율. 1이 원래 속도")]
    [SerializeField] private float _loopSpeedFrom = 1f;

    [Label("마지막 동작 속도", "반복 구간의 마지막 동작 재생 속도 배율. 중간 동작은 가속 곡선을 따라 둘 사이를 지난다")]
    [SerializeField] private float _loopSpeedTo = 1f;

    [Tooltip("반복 구간의 가속 곡선. 가로 = 구간 진행(0 처음 동작 ~ 1 마지막 동작), 세로 = 첫 속도(0)에서 마지막 속도(1)까지의 비율. " +
             "기본값은 처음엔 거의 그대로 가다가 끝에서 확 빨라진다. 직선으로 하려면 (0,0)-(1,1)을 직선으로 둔다")]
    [SerializeField]
    private AnimationCurve _loopSpeedCurve = new AnimationCurve(
        new Keyframe(0f, 0f, 0f, 0f),
        new Keyframe(1f, 1f, 3f, 0f));   // 이 접선 값이면 정확히 t의 세제곱 곡선이다

    [Label("마지막 동작 연출 세기", "반복 구간의 마지막 동작에서 게임필 큐(흔들림, FOV, 눈에 보이는 연출)와 착탄 연출에 곱하는 세기. 첫 동작은 1이고 뒤로 갈수록 일정하게 이 값까지 커진다. 1이면 변화 없음")]
    [SerializeField] private float _loopFeelTo = 1f;

    [Label("착지 연출", "스킬이 공중에서 끝났을 때, 그 뒤 땅에 닿는 순간 낼 연출. 비워 두면 없음")]
    [SerializeField] private GameFeelProfile _landFeel;

    [Label("분위기 연출", "스킬을 쓰는 동안 계속 켜 두는 연출 (화면이 살짝 어두워지고 안개가 끼는 등). 스킬이 끝나면 서서히 사라진다. 비워 두면 없음")]
    [SerializeField] private GameFeelProfile _moodFeel;

    [Label("스킬 중 시점 고정", "켜면 이 스킬을 쓰는 동안 시점 입력(마우스/오른쪽 스틱)으로 스킬 카메라를 돌릴 수 없다. 끄면 연출 구도에서 조금 돌릴 수 있다")]
    [SerializeField] private bool _lockLookInput;

    [Label("스킬 중 하늘 어둡게", "켜면 이 스킬을 쓰는 동안 하늘(배경)만 컷신 영상처럼 어두운 남색으로 서서히 바뀐다. 캐릭터와 지형은 그대로다. 스킬이 끝나면 서서히 돌아온다")]
    [SerializeField] private bool _darkenSky;

    [Label("스킬 중 교체 막기", "켜면 이 스킬을 쓰는 동안 캐릭터 교체 키가 먹히지 않는다 (끊기면 안 되는 컷신 스킬용). 끄면 언제든 바로 교체되고 슬로우와 화면 연출이 풀린다")]
    [SerializeField] private bool _blockPartySwitch;

    [Label("스킬 중 무적", "켜면 이 스킬을 시전하는 동안 모든 공격(패링 전용 공격 포함)과 기절을 받지 않는다")]
    [SerializeField] private bool _invincible;

    public bool Invincible => _invincible;
    public bool BlockPartySwitch => _blockPartySwitch;
    public SkillStep[] Steps => _steps;
    public GameFeelProfile MoodFeel => _moodFeel;
    public bool LockLookInput => _lockLookInput;
    public bool DarkenSky => _darkenSky;
    public GameFeelProfile LandFeel => _landFeel;
    public int LoopStart => ResolveIndex(_loopStartId, _loopStart);
    public int LoopEnd => ResolveIndex(_loopEndId, _loopEnd);
    public int LoopCount => _loopCount;

    // 반복 구간 안에서 position번째(0부터, 전체 반복을 통틀어) 동작의 재생 속도 배율. total은 구간 전체 동작 수
    public float GetLoopSpeed(int position, int total)
    {
        float t = total > 1 ? (float)position / (total - 1) : 0f;
        float blend = _loopSpeedCurve != null && _loopSpeedCurve.length > 0
            ? Mathf.Clamp01(_loopSpeedCurve.Evaluate(t))
            : t;

        return Mathf.Lerp(_loopSpeedFrom, _loopSpeedTo, blend);
    }

    // 반복 구간 안에서 position번째(0부터, 전체 반복을 통틀어) 동작의 연출 세기 배율. total은 구간 전체 동작 수
    public float GetLoopFeelScale(int position, int total)
    {
        float t = total > 1 ? (float)position / (total - 1) : 0f;

        return Mathf.Lerp(1f, _loopFeelTo, Mathf.Clamp01(t));
    }

    public float NoTargetDistance => _noTargetDistance;
    public float Cooldown => _cooldown;

    // 단계 ID의 번호. 비었거나 없으면 -1
    public int IndexOfStep(string id)
    {
        if (string.IsNullOrEmpty(id) || _steps == null)
            return -1;

        for (int i = 0; i < _steps.Length; i++)
        {
            if (_steps[i] != null && _steps[i].Id == id)
                return i;
        }

        return -1;
    }

    // ID가 있고 찾으면 그 번호, 아니면 저장된 번호
    private int ResolveIndex(string id, int fallback)
    {
        int index = IndexOfStep(id);

        return index >= 0 ? index : fallback;
    }

    private void OnValidate()
    {
        // ID로 정한 반복 구간은 단계 번호가 바뀌어도 인스펙터의 번호가 따라오게 맞춘다
        _loopStart = ResolveIndex(_loopStartId, _loopStart);
        _loopEnd = ResolveIndex(_loopEndId, _loopEnd);

        _cooldown = Mathf.Max(0f, _cooldown);
        _noTargetDistance = Mathf.Max(1f, _noTargetDistance);

        int last = Mathf.Max(0, _steps != null ? _steps.Length - 1 : 0);
        _loopStart = Mathf.Clamp(_loopStart, 0, last);
        _loopEnd = Mathf.Clamp(_loopEnd, _loopStart, last);
        _loopCount = Mathf.Max(1, _loopCount);
        _loopSpeedFrom = Mathf.Max(0.1f, _loopSpeedFrom);
        _loopSpeedTo = Mathf.Max(0.1f, _loopSpeedTo);
        _loopFeelTo = Mathf.Max(0f, _loopFeelTo);

        WarnDuplicateStepIds();
    }

    // 같은 ID가 두 단계에 있으면 ID로 찾는 쪽이 첫 번째만 보게 되므로 미리 알려 준다 (편집기에서만)
    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    private void WarnDuplicateStepIds()
    {
        if (_steps == null)
            return;

        for (int i = 0; i < _steps.Length; i++)
        {
            string id = _steps[i] != null ? _steps[i].Id : null;

            if (string.IsNullOrEmpty(id))
                continue;

            for (int j = i + 1; j < _steps.Length; j++)
            {
                if (_steps[j] != null && _steps[j].Id == id)
                    Debug.LogWarning($"스킬 '{name}'의 {i}번과 {j}번 단계가 같은 ID '{id}'를 쓰고 있습니다. ID는 한 스킬 안에서 겹치면 안 됩니다.", this);
            }
        }
    }
}
