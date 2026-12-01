using Spawn.Wave;
using UnityEngine;

// 입장연출로 등장한 보스를 웨이브에 넘긴다. 연출·보스 공격 로직은 각각의 컴포넌트가 맡는다.
// 보스 웨이브가 중단되면(체크포인트 부활, 이탈) 결계·등장 연출·보스를 처음 상태로 되감아, 다시 결계를 깨고 보스전을 시작할 수 있게 한다.
public class BossWaveRegistration : MonoBehaviour
{
    [SerializeField] private BossAppearanceSequence _appearance;
    [SerializeField] private WavePoint _wave;
    [SerializeField] private WaveMonster _boss;

    // 등장 연출이 켜는 씬의 보스 (테스트 스위치 등이 읽는다)
    public WaveMonster Boss => _boss;
    // 되감을 결계 실드. 비워 두면 등장 연출과 같은 오브젝트에서 찾는다
    [SerializeField] private BossBarrierShield _shield;
    // 되감을 결계 돔. 비워 두면 자식에서 찾는다
    [SerializeField] private BossBarrierDome _dome;

    private WaveController _controller;

    private void Awake()
    {
        if (_shield == null && _appearance != null)
            _appearance.TryGetComponent(out _shield);

        if (_dome == null)
            _dome = GetComponentInChildren<BossBarrierDome>(true);

        _controller = FindFirstObjectByType<WaveController>();
    }

    private void OnEnable()
    {
        if (_appearance != null)
            _appearance.BattleStarted += RegisterBoss;

        if (_controller != null)
            _controller.OnWaveAborted += OnWaveAborted;
    }

    private void OnDisable()
    {
        if (_appearance != null)
            _appearance.BattleStarted -= RegisterBoss;

        if (_controller != null)
            _controller.OnWaveAborted -= OnWaveAborted;
    }

    // 광원 자리를 등장 연출이 먼저 되돌려야 실드가 그 자리에서 광원을 다시 띄운다
    private void OnWaveAborted(WavePoint wave)
    {
        if (wave != _wave)
            return;

        if (_appearance != null)
            _appearance.ResetAppearance();

        if (_shield != null)
            _shield.ResetBarrier();

        if (_dome != null)
            _dome.ResetDome();
    }

    private void RegisterBoss()
    {
        if (_wave == null || !_wave.TryStartWithBoss(_boss))
            Debug.LogError("[BossWave] 등장한 보스를 웨이브에 등록하지 못했습니다. WavePoint와 보스 상태를 확인하세요.", this);
    }
}
