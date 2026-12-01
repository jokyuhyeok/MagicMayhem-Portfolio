using UnityEngine;

// 이동(Locomotion) 중에만 팔 레이어(Arms)를 켠다
// 팔 레이어는 오른팔·오른손가락만 덮는 마스크로 Run_Loop_F_0의 오른팔을 K_Run 위에 씌운다 (달릴 때 오른팔을 덜 휘젓게)
//   기본 레이어와 박자가 묶인(Synced) 레이어라 다리 박자에 맞춰 재생된다 (시작 위상은 두 클립의 왼다리가 가장 앞에 오는 시점으로 맞춤)
// 공격·스킬·회피 같은 다른 동작 중에는 팔이 덮이지 않게 가중치를 0으로 내린다
//   1. 기본 레이어(0)의 지금 상태가 Locomotion이고 다른 상태로 넘어가는 중이 아니면 목표 1, 아니면 0
//   2. 가중치는 Blend Time 동안 부드럽게 옮긴다
public class PlayerBArmLayer : MonoBehaviour
{
    private static readonly int s_locomotionHash = Animator.StringToHash("Locomotion");

    [Tooltip("B 애니메이터")]
    [SerializeField] private Animator _animator;
    [Tooltip("팔 레이어 이름 (PlayerBController)")]
    [SerializeField] private string _layerName = "Arms";
    [Tooltip("켜고 끌 때 가중치가 옮겨 가는 시간(초)")]
    [SerializeField] private float _blendTime = 0.15f;

    private int _layerIndex = -1;
    private float _weight;

    // --------------------- Unity 함수 -------------------------------------------------

    private void Awake()
    {
        if (_animator == null) _animator = GetComponentInChildren<Animator>();

        if (_animator == null)
        {
            Debug.LogError("PlayerBArmLayer에 Animator를 연결해주세요.", this);
            enabled = false;
            return;
        }

        _layerIndex = _animator.GetLayerIndex(_layerName);

        if (_layerIndex < 0)
        {
            Debug.LogError($"PlayerBArmLayer: 애니메이터에 '{_layerName}' 레이어가 없습니다.", this);
            enabled = false;
        }
    }

    private void OnValidate()
    {
        _blendTime = Mathf.Max(0f, _blendTime);
    }

    private void Update()
    {
        float target = IsLocomotion() ? 1f : 0f;
        float step = _blendTime > 0f ? Time.deltaTime / _blendTime : 1f;

        _weight = Mathf.MoveTowards(_weight, target, step);
        _animator.SetLayerWeight(_layerIndex, _weight);
    }

    // --------------------- 내부 처리 ---------------------------------------------------

    // 기본 레이어가 이동 상태에 머물러 있는가 (다른 동작으로 넘어가는 중이면 아니다)
    private bool IsLocomotion()
    {
        if (_animator.IsInTransition(0)) return _animator.GetNextAnimatorStateInfo(0).shortNameHash == s_locomotionHash;

        return _animator.GetCurrentAnimatorStateInfo(0).shortNameHash == s_locomotionHash;
    }
}
