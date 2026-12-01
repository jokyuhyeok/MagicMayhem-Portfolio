using UnityEngine;

// 스킬 하나의 데이터: 모션 조각 목록, 쿨타임·충전·콤보, 보호(슈퍼아머·회피 취소), 강화, 타겟, 폭발, 폭발 카메라, 컷씬
// 폭발·컷씬은 필요한 스킬만 켠다 (E = 납도 폭발, R = 컷씬)
// PlayerBSkill이 이 에셋을 끼워 쓴다. 만들기: Create > PlayerB > Skill Data
[CreateAssetMenu(fileName = "Skill_PlayerB_", menuName = "PlayerB/Skill Data")]
public class PlayerBSkillData : ScriptableObject
{
    [Tooltip("위에서부터 순서대로 재생할 모션 조각들. 조각의 ClipEnd에 닿으면 다음 조각으로 넘어간다")]
    [SerializeField] private PlayerBMotionPiece[] _pieces;

    [Tooltip("스킬을 다시 쓸 수 있을 때까지의 시간(초). 스킬이 끝나거나 끊긴 순간부터 센다. 충전형이면 1개가 차는 시간")]
    [SerializeField, Min(0f)] private float _cooldown = 5f;

    [Header("Charges / Combo")]
    [Tooltip("모아 둘 수 있는 횟수. 1 = 보통 스킬 (쿨타임). 3 = 3번까지 연달아 쓰고 하나씩 다시 찬다 (Q)")]
    [SerializeField, Min(1)] private int _maxCharges = 1;

    [Tooltip("콤보 묶음마다 조각 수 (위에서부터 차례로). 비우면 한 번에 모든 조각을 재생한다. 예: 1, 1, 1 = 한 번 쓸 때 조각 하나씩 3콤보")]
    [SerializeField] private int[] _comboSizes;

    [Tooltip("한 묶음이 끝난 뒤 이 시간(초) 안에 다시 쓰면 다음 묶음. 지나거나 이동·다른 행동을 하면 처음 묶음부터")]
    [SerializeField, Min(0f)] private float _comboInterval = 0.8f;

    [Tooltip("켜면 시전할 때 사거리 안에 적이 없으면 이번 한 번으로 남은 충전을 모두 쓴다 (Q: 적 없이 이동기로 3연속 쓰지 못하게. 11/24)")]
    [SerializeField] private bool _noTargetUsesAllCharges = false;

    [Header("Protection")]
    [Tooltip("켜면 스킬 중 맞아도 끊기지 않는다 (피해는 받는다. 무적과 다르다). 끄면 맞는 순간 스킬이 끊기고 피격 동작 (쿨타임은 유지)")]
    [SerializeField] private bool _superArmor = true;

    [Tooltip("켜면 스킬 중 회피로 스킬을 끊을 수 있다. 끄면 회피 입력을 무시한다 (11/13 회의 기본값)")]
    [SerializeField] private bool _canDodgeCancel = false;

    [Header("Enhance")]
    [Tooltip("스킬창 왼쪽 강화 노드를 골랐을 때")]
    [SerializeField] private PlayerBSkillEnhance _enhanceLeft = new PlayerBSkillEnhance();

    [Tooltip("스킬창 오른쪽 강화 노드를 골랐을 때")]
    [SerializeField] private PlayerBSkillEnhance _enhanceRight = new PlayerBSkillEnhance();

    [Header("Target")]
    [Tooltip("시전할 때 이 거리(m) 안에서 가장 가까운 적을 타겟으로 삼는다")]
    [SerializeField, Min(0f)] private float _targetRange = 8f;

    [Tooltip("고정한 적이 없을 때 이 시간(초) 안에 때린 적을 가장 가까운 적보다 먼저 노린다. 0이면 쓰지 않는다 (R = 5)")]
    [SerializeField, Min(0f)] private float _recentTargetTime = 0f;

    [Tooltip("타겟이 없으면 바라보는 방향으로 이만큼(m) 앞의 지점을 타겟 대신 쓴다 (허공 시전)")]
    [SerializeField, Min(0.5f)] private float _noTargetDistance = 3f;

    [Tooltip("스킬이 끝날 때 조각의 슬로우가 남아 있으면 이 시간(초, 실제 시간) 동안 풀린다")]
    [SerializeField, Min(0f)] private float _timeResumeTime = 0.3f;

    [Header("Explosion")]
    [Tooltip("켜면 정한 조각·시점에 중심 주변 폭발을 낸다 (E). 끄면 폭발 없음, 아래 폭발 칸은 쓰지 않는다")]
    [SerializeField] private bool _useExplosion = false;

    [Tooltip("폭발이 나는 조각 번호 (Pieces 순서, 0부터). 검을 넣는 조각")]
    [SerializeField, Min(0)] private int _explosionPiece = 0;

    [Tooltip("그 조각의 몇 % 지점에서 폭발할지 (클립 전체 길이 기준 0~1). 검이 칼집에 들어가는 순간")]
    [SerializeField, Range(0f, 1f)] private float _explosionTime = 0.5f;

    [Tooltip("타겟(중심점)을 기준으로 이 반경(m) 안의 적을 모두 맞힌다")]
    [SerializeField, Min(0.1f)] private float _explosionRadius = 3f;

    [Tooltip("폭발 피해량 (임시값)")]
    [SerializeField, Min(0f)] private float _explosionDamage = 30f;

    [Tooltip("폭발에 맞은 적마다 쌓을 불. 스킬 하나의 합(판정 구간들 + 폭발)이 30이 되게 나눈다 (기획서)")]
    [SerializeField, Min(0f)] private float _explosionElementAmount = 15f;

    [Tooltip("이 레이어의 콜라이더가 폭발 중심과 적 사이를 막으면 피해가 없다 (벽 차단). 벽 전용 레이어가 생기기 전까지 Everything")]
    [SerializeField] private LayerMask _explosionWallMask = ~0;

    [Tooltip("폭발할 때 낼 연출 (카메라 흔들림 등). 비워 두면 연출 없음")]
    [SerializeField] private GameFeelProfile _explosionFeel;

    [Tooltip("폭발할 때 중심에 낼 이펙트. 비워 두면 없음")]
    [SerializeField] private PlayerBCenterEffect _explosionEffect = new PlayerBCenterEffect();

    [Header("Explosion Camera")]
    [Tooltip("켜면 폭발 순간 아래 샷으로 바꾼다. 스킬이 끝나면 평소 카메라로 돌아간다 (여운 없음, A와 같음)")]
    [SerializeField] private bool _useExplosionShot = true;

    [Tooltip("폭발 순간의 샷 (A와 같은 형식)")]
    [SerializeField] private SkillShot _explosionCameraShot = new SkillShot();

    [Header("Mirror Clones")]
    [Tooltip("켜면 스킬 중심을 기준으로 B를 돌려 놓은 자리에 B와 똑같은 분신을 보여 준다 (강화 E). 보이기만 한다")]
    [SerializeField] private bool _useMirrorClones = false;

    [Tooltip("분신 수. 중심 둘레를 같은 각도로 나눈다 (2 = B와 함께 삼각형)")]
    [SerializeField, Min(1)] private int _mirrorCount = 2;

    [Tooltip("분신이 나타나는 조각 번호 (이 조각이 시작될 때)")]
    [SerializeField, Min(0)] private int _mirrorStartPiece = 3;

    [Tooltip("분신이 B 쪽으로 돌아 들어가 합쳐지는 조각 번호 (이 조각이 시작될 때부터)")]
    [SerializeField, Min(0)] private int _mirrorMergePiece = 5;

    [Tooltip("합쳐지는 데 걸리는 시간(초)")]
    [SerializeField, Min(0.01f)] private float _mirrorMergeTime = 0.15f;

    [Header("Cutscene")]
    [Tooltip("R 궁극기: 영상 컷씬. 끝나면 조각(마무리 모션)을 재생한다")]
    [SerializeField] private PlayerBSkillCutsceneData _cutscene = new PlayerBSkillCutsceneData();

    public PlayerBMotionPiece[] Pieces => _pieces;
    public float Cooldown => _cooldown;

    public int MaxCharges => _maxCharges;
    public int[] ComboSizes => _comboSizes;
    public float ComboInterval => _comboInterval;
    public bool NoTargetUsesAllCharges => _noTargetUsesAllCharges;

    public bool SuperArmor => _superArmor;
    public bool CanDodgeCancel => _canDodgeCancel;

    public float TargetRange => _targetRange;
    public float NoTargetDistance => _noTargetDistance;
    public float RecentTargetTime => _recentTargetTime;
    public float TimeResumeTime => _timeResumeTime;

    public bool UseExplosion => _useExplosion;
    public int ExplosionPiece => _explosionPiece;
    public float ExplosionTime => _explosionTime;
    public float ExplosionRadius => _explosionRadius;
    public float ExplosionDamage => _explosionDamage;
    public float ExplosionElementAmount => _explosionElementAmount;
    public LayerMask ExplosionWallMask => _explosionWallMask;
    public GameFeelProfile ExplosionFeel => _explosionFeel;
    public PlayerBCenterEffect ExplosionEffect => _explosionEffect;

    public bool UseExplosionShot => _useExplosionShot;
    public SkillShot ExplosionCameraShot => _explosionCameraShot;

    public bool UseMirrorClones => _useMirrorClones;
    public int MirrorCount => _mirrorCount;
    public int MirrorStartPiece => _mirrorStartPiece;
    public int MirrorMergePiece => _mirrorMergePiece;
    public float MirrorMergeTime => _mirrorMergeTime;

    public PlayerBSkillCutsceneData Cutscene => _cutscene;

    // 콤보 묶음 수 (비어 있으면 1)
    public int ComboCount
    {
        get
        {
            if (_comboSizes == null || _comboSizes.Length == 0) return 1;
            return _comboSizes.Length;
        }
    }

    // 고른 쪽 강화 효과 (안 골랐으면 null)
    public PlayerBSkillEnhance GetEnhance(PlayerBSkillEnhanceSide side)
    {
        if (side == PlayerBSkillEnhanceSide.Left) return _enhanceLeft;
        if (side == PlayerBSkillEnhanceSide.Right) return _enhanceRight;
        return null;
    }

    // 이번 시전에 쓸 데이터: 고른 쪽 강화에 강화 스킬 데이터가 있으면 그것, 없으면 이 데이터
    public PlayerBSkillData GetCastData(PlayerBSkillEnhanceSide side)
    {
        PlayerBSkillEnhance enhance = GetEnhance(side);

        if (enhance != null && enhance.EnhancedSkill != null && enhance.EnhancedSkill.IsValid()) return enhance.EnhancedSkill;

        return this;
    }

    // 강화를 반영한 쿨타임 (충전형이면 1개 충전 시간)
    public float GetCooldown(PlayerBSkillEnhanceSide side)
    {
        PlayerBSkillEnhance enhance = GetEnhance(side);
        if (enhance == null) return _cooldown;
        return _cooldown * enhance.CooldownScale;
    }

    // 강화를 반영한 피해 배율 (판정 구간, 범위 타격, 폭발, 컷씬)
    public float GetDamageScale(PlayerBSkillEnhanceSide side)
    {
        PlayerBSkillEnhance enhance = GetEnhance(side);
        if (enhance == null) return 1f;
        return enhance.DamageScale;
    }

    // 강화를 반영한 폭발 불 (강화가 덮어쓰면 그 값)
    public float GetExplosionElement(PlayerBSkillEnhanceSide side)
    {
        PlayerBSkillEnhance enhance = GetEnhance(side);
        if (enhance != null && enhance.ExplosionElementAmount >= 0f) return enhance.ExplosionElementAmount;
        return _explosionElementAmount;
    }

    // 콤보 묶음 번호 → 첫 조각 번호와 조각 수. 콤보가 없으면 전체
    public void GetComboRange(int combo, out int first, out int count)
    {
        if (_comboSizes == null || _comboSizes.Length == 0)
        {
            first = 0;
            count = _pieces.Length;
            return;
        }

        combo = Mathf.Clamp(combo, 0, _comboSizes.Length - 1);
        first = 0;

        for (int i = 0; i < combo; i++)
        {
            first += _comboSizes[i];
        }

        count = _comboSizes[combo];
    }

    // 조각이 1개 이상이고, 모든 조각이 재생 가능하고, 콤보 묶음 합이 조각 수와 같은가
    public bool IsValid()
    {
        if (_pieces == null || _pieces.Length == 0) return false;

        for (int i = 0; i < _pieces.Length; i++)
        {
            if (!_pieces[i].IsValid()) return false;
        }

        if (_comboSizes == null || _comboSizes.Length == 0) return true;

        int total = 0;

        for (int i = 0; i < _comboSizes.Length; i++)
        {
            if (_comboSizes[i] <= 0) return false;
            total += _comboSizes[i];
        }

        return total == _pieces.Length;
    }
}
