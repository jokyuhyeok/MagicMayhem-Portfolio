using UnityEngine;

// 납도할 때 칼을 고쳐 잡는다 (E: Power_Attack 납도 구간. 팩 모션은 칼을 반대로 쥔 채 넣는 동작이라 B 칼이 위로 서 버린다)
// PlayerBSkill이 조각이 시작될 때 SetSheathe(조각의 SheatheGrip)를, 스킬이 끝나거나 끊길 때 SetSheathe(false)를 부른다
// 켜면 오른손 아래 Sword의 로컬 회전·위치를 BlendTime 동안 납도 값으로 옮기고, 끄면 원래대로 돌린다
// 납도 값은 칼이 칼집에 들어가는 순간(폭발 시점 81%) 칼날이 칼집 축과 겹치도록 맞춘 값이다
// (손이 칼집 입구보다 앞에 있어 위치도 칼집 축 위로 10cm쯤 옮긴다 → 칼날이 칼집 안에 들어가 보인다)
public class PlayerBSwordGrip : MonoBehaviour
{
    [Tooltip("오른손 아래 칼 (Sword). 이 오브젝트의 로컬 회전·위치를 바꾼다")]
    [SerializeField] private Transform _sword;

    [Tooltip("납도할 때 Sword의 로컬 회전(도). 납도 순간 칼날이 칼집과 나란하게 맞춘다")]
    [SerializeField] private Vector3 _sheatheEuler = Vector3.zero;

    [Tooltip("납도할 때 Sword의 로컬 위치. 납도 순간 칼날이 칼집 축 위에 오게 맞춘다")]
    [SerializeField] private Vector3 _sheathePosition = Vector3.zero;

    [Tooltip("고쳐 잡는 데 걸리는 시간(초). 0이면 바로")]
    [SerializeField, Min(0f)] private float _blendTime = 0.12f;

    private Quaternion _normalRotation; // 평소 Sword 로컬 회전 (시작할 때 기억)
    private Vector3 _normalPosition;    // 평소 Sword 로컬 위치
    private float _weight;              // 0 = 평소, 1 = 납도 자세
    private bool _sheathe;              // 지금 납도 각도로 가는 중인가

    // --------------------- Unity 함수 -------------------------------------------------

    private void Awake()
    {
        if (_sword == null)
        {
            Debug.LogError("PlayerBSwordGrip에 칼(Sword)을 연결해주세요.", this);
            enabled = false;
            return;
        }

        _normalRotation = _sword.localRotation;
        _normalPosition = _sword.localPosition;
    }

    private void OnDisable()
    {
        // B가 꺼지면(교체로 퇴장 등) 평소 잡는 법으로 되돌려 둔다
        _sheathe = false;
        _weight = 0f;

        if (_sword == null) return;

        _sword.localRotation = _normalRotation;
        _sword.localPosition = _normalPosition;
    }

    private void LateUpdate()
    {
        float target = _sheathe ? 1f : 0f;

        if (_weight == target) return;

        if (_blendTime <= 0f) _weight = target;
        else _weight = Mathf.MoveTowards(_weight, target, Time.deltaTime / _blendTime);

        _sword.localRotation = Quaternion.Slerp(_normalRotation, Quaternion.Euler(_sheatheEuler), _weight);
        _sword.localPosition = Vector3.Lerp(_normalPosition, _sheathePosition, _weight);
    }

    // --------------------- 스킬이 부르는 함수 --------------------------------------------

    // sheathe = true면 납도 각도로, false면 평소 잡는 법으로 (BlendTime 동안)
    public void SetSheathe(bool sheathe)
    {
        _sheathe = sheathe;
    }
}
