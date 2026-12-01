using UnityEngine;

// 총을 쏠 때와 총알이 터질 때 눈에 보이는 이펙트를 낸다.
// PlayerAFire의 이벤트를 구독만 하므로 발사 로직과 분리돼 있다 (이펙트를 빼거나 바꿔도 발사는 그대로다).
//
//   총구:  Fired 이벤트 -> 쏜 총구(왼쪽/오른쪽)의 프리팹을 조준 방향으로 만든다. 총구에 붙이면 총을 따라다닌다
//   착탄:  ProjectileImpacted 이벤트 -> 터진 지점에 만든다 (표면 법선은 아직 없어서 방향 없는 이펙트용)
//   궤적:  총알 프리팹의 자식(PlayerAProjectile의 Trail)이 맡는다. 이 컴포넌트와 상관없다
//
// 프리팹의 파티클은 Stop Action을 Destroy로 두면 끝났을 때 스스로 지워진다.
// 그래도 남지 않게 안전 수명(_lifetime) 뒤에 한 번 더 지운다.
// 화면 전체 연출(카메라 흔들림 등)은 여기가 아니라 PlayerAFire의 _fireFeel에서 한다.
public class PlayerAFireEffects : MonoBehaviour
{
    [Header("References")]
    [Tooltip("이벤트를 받아 올 PlayerAFire. 같은 캐릭터의 것을 연결한다")]
    [SerializeField] private PlayerAFire _fire;

    [Header("Muzzle")]
    [Tooltip("왼쪽 총구(OnFire(0))에서 낼 이펙트 프리팹. 비워 두면 연출 없음")]
    [SerializeField] private GameObject _leftMuzzleEffect;
    [Tooltip("오른쪽 총구(OnFire(1))에서 낼 이펙트 프리팹. 비워 두면 연출 없음")]
    [SerializeField] private GameObject _rightMuzzleEffect;
    [Tooltip("켜면 총구 Transform의 자식으로 만들어 총을 따라다닌다. 끄면 쏜 자리에 그대로 둔다. 총구의 스케일이 1이 아니면 이펙트도 그만큼 커지거나 작아진다")]
    [SerializeField] private bool _attachToMuzzle = true;

    [Header("Impact")]
    [Tooltip("총알이 무언가에 맞아 터진 지점에서 낼 이펙트 프리팹. 비워 두면 연출 없음")]
    [SerializeField] private GameObject _impactEffect;

    [Header("Lifetime")]
    [Tooltip("이펙트를 지우기까지의 안전 시간(초). 파티클이 먼저 끝나 스스로 지워지면 그때 사라진다. 0이면 지우지 않는다")]
    [SerializeField] private float _lifetime = 2f;

    private void Awake()
    {
        if (_fire == null)
        {
            Debug.LogError("PlayerAFireEffects에 PlayerAFire를 연결해주세요.", this);
            enabled = false;
        }
    }

    private void OnEnable()
    {
        if (_fire == null)
            return;

        _fire.Fired += OnFired;
        _fire.ProjectileImpacted += OnProjectileImpacted;
    }

    private void OnDisable()
    {
        if (_fire == null)
            return;

        _fire.Fired -= OnFired;
        _fire.ProjectileImpacted -= OnProjectileImpacted;
    }

    // origin = 총구 위치, aimEnd = 조준 끝점. 조준 끝점 쪽을 바라보게 만든다
    private void OnFired(int muzzleIndex, Vector3 origin, Vector3 aimEnd)
    {
        GameObject prefab = muzzleIndex == 0 ? _leftMuzzleEffect : muzzleIndex == 1 ? _rightMuzzleEffect : null;

        if (prefab == null)
            return;

        Vector3 toAim = aimEnd - origin;
        Quaternion rotation = toAim.sqrMagnitude > 0.000001f ? Quaternion.LookRotation(toAim) : Quaternion.identity;
        Transform parent = _attachToMuzzle ? _fire.GetFirePoint(muzzleIndex) : null;

        Spawn(prefab, origin, rotation, parent);
    }

    private void OnProjectileImpacted(Vector3 point)
    {
        if (_impactEffect == null)
            return;

        Spawn(_impactEffect, point, Quaternion.identity, null);
    }

    private void Spawn(GameObject prefab, Vector3 position, Quaternion rotation, Transform parent)
    {
        PlayerACombatPool.Instance.SpawnEffect(prefab, position, rotation, parent, _lifetime);
    }
}
