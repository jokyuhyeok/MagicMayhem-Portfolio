using System.Collections.Generic;
using Enemy;
using Spawn.Wave;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// 게임 코드의 이벤트에 소리를 연결한다. 다른 팀원 스크립트를 고치지 않도록 여기서 구독만 한다.
// 씬이 열릴 때와 이후 주기적으로 대상을 찾아 새로 생긴 것(웨이브로 나온 적, 런타임에 만든 버튼 등)도 연결한다.
//
// 같은 프레임에 일어난 일을 LateUpdate에서 한 번에 판단하는 소리
//   교체지원 패링:   같은 프레임에 패링 교체가 있으면 일반 교체음 대신 패링음
// A 일반 공격 명중/벽 착탄은 총알이 터질 때 직접 알려 주는 PlayerAProjectile.Impacted(적에게 맞았는지)로 고른다
// AudioManager와 같은 오브젝트에 붙는다
[RequireComponent(typeof(AudioManager))]
public class AudioEventHooks : MonoBehaviour
{
    // 패링 교체 뒤 반격(지원 돌격)으로 인정하는 시간
    private const float CounterWindow = 4f;

    [SerializeField, Min(0.1f)]
    [Tooltip("새로 생긴 적·버튼을 찾는 주기 (초)")]
    private float _scanInterval = 0.5f;

    [SerializeField]
    [Tooltip("씬의 모든 버튼·토글·슬라이더에 클릭/마우스 올림 소리를 붙인다")]
    private bool _autoUiSounds = true;

    private readonly HashSet<int> _hooked = new();
    private float _nextScan;
    private bool _rewardWasOpen;

    // 이번 프레임에 모은 일
    private bool _switchedThisFrame;
    private bool _switchedToA;
    private bool _parryThisFrame;
    private bool _parryToA;

    // 엘리트 다람쥐 콤보 타격 소리 (같은 프레임에 도토리가 나가면 취소)
    private bool _clawPending;
    private Vector3 _clawPoint;
    private int _acornFrame = -1;

    // 패링 교체 뒤 반격 대기
    private float _aCounterUntil = -1f;
    private bool _bAwaitingCounterSkill;
    private float _bCounterUntil = -1f;

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
        GamePause.Changed += OnPauseChanged;
        PlayerAProjectile.Impacted += OnProjectileImpacted;
        EnemySpawnReveal.Revealed += OnSpawnRevealed;
        EnemyProjectile.Launched += OnEnemyProjectileLaunched;
        EnemyProjectile.Impacted += OnEnemyProjectileImpacted;
        LusifGroundStrike.Struck += OnGroundStrike;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        GamePause.Changed -= OnPauseChanged;
        PlayerAProjectile.Impacted -= OnProjectileImpacted;
        EnemySpawnReveal.Revealed -= OnSpawnRevealed;
        EnemyProjectile.Launched -= OnEnemyProjectileLaunched;
        EnemyProjectile.Impacted -= OnEnemyProjectileImpacted;
        LusifGroundStrike.Struck -= OnGroundStrike;
    }

    // A 탄이 터졌다: 적에게 맞았으면 명중음, 벽·지면이면 벽 착탄음 (허공으로 날아간 탄은 소리 없음). 탄 하나에 한 번
    private static void OnProjectileImpacted(Vector3 point, bool hitEnemy)
    {
        AudioManager.Play(hitEnemy ? SoundKey.PlayerAHit : SoundKey.PlayerAHitWall, point);
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Single) _hooked.Clear();
        _nextScan = 0f;
        _aCounterUntil = _bCounterUntil = -1f;
        _bAwaitingCounterSkill = false;
    }

    private void Update()
    {
        if (Time.unscaledTime >= _nextScan)
        {
            _nextScan = Time.unscaledTime + _scanInterval;
            Scan();
        }

        // 오프닝 컷신도 같은 방식으로 게임을 멈추지만 보상 창이 아니므로 소리를 내지 않는다
        // 처치 연출이 없거나(시작하지 못함) 기운이 걷히기 전에 끝났으면 필드 BGM으로 돌아간다
        if (AudioManager.BossStage == BossBgmStage.Defeat && !BossDefeatSequence.IsPlaying) AudioManager.SetBossStage(BossBgmStage.None);

        bool rewardOpen = PlayerTime.RewardPaused && !UI.OpeningCutscene.IsPlaying;
        if (rewardOpen && !_rewardWasOpen) AudioManager.Play(SoundKey.UiRewardOpen);
        _rewardWasOpen = rewardOpen;
    }

    private void LateUpdate()
    {
        // 엘리트 다람쥐 콤보의 타격 알림은 그 타의 투사체를 던지기 직전에 온다. 같은 프레임에 도토리가 나갔으면 할퀴기 소리는 내지 않는다
        if (_clawPending)
        {
            _clawPending = false;
            if (_acornFrame != Time.frameCount) AudioManager.Play(SoundKey.SquirrelClaw, _clawPoint);
        }

        // 교체·패링 소리는 새로 들어오는 캐릭터 것이 난다 (A와 B가 따로다)
        if (_parryThisFrame) AudioManager.Play(_parryToA ? SoundKey.PlayerAParry : SoundKey.PlayerParry);
        else if (_switchedThisFrame) AudioManager.Play(_switchedToA ? SoundKey.PlayerASwitchIn : SoundKey.PartySwitch);

        _switchedThisFrame = false;
        _switchedToA = false;
        _parryThisFrame = false;
        _parryToA = false;
    }

    private void OnPauseChanged(bool paused) => AudioManager.Play(paused ? SoundKey.UiPauseOpen : SoundKey.UiPauseClose);

    // 처음 보는 오브젝트면 true (한 번만 구독하도록)
    private bool First(Object obj) => _hooked.Add(obj.GetInstanceID());

    private static T[] All<T>() where T : Object => FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);

    private void Scan()
    {
        ScanFlow();
        ScanPlayerA();
        ScanPlayerB();
        ScanParty();
        ScanEnemies();

        if (_autoUiSounds)
        {
            foreach (var s in All<Selectable>())
                if (First(s) && !s.TryGetComponent<UiSoundHook>(out _)) s.gameObject.AddComponent<UiSoundHook>();
        }
    }

    private void ScanFlow()
    {
        foreach (var c in All<WaveController>())
        {
            if (!First(c)) continue;
            c.OnWaveStarted += _ => { AudioManager.SetBattle(true); AudioManager.Play(SoundKey.WaveStart); };
            // 보스를 처치하면 처치 연출에서 어두운 기운이 걷힐 때까지 BGM을 끈다. 전멸·이탈이면 바로 필드 BGM으로 돌아간다
            c.OnWaveCleared += _ => { AudioManager.SetBattle(false); AudioManager.SetBossStage(InBossFight ? BossBgmStage.Defeat : BossBgmStage.None); AudioManager.Play(SoundKey.WaveClear); };
            c.OnWaveAborted += _ => { AudioManager.SetBattle(false); AudioManager.SetBossStage(BossBgmStage.None); AudioManager.Play(SoundKey.WaveFail); };
        }
    }

    private void ScanPlayerA()
    {
        foreach (var c in All<PlayerAAttack>())
        {
            if (!First(c)) continue;
            c.AttackStarted += step =>
            {
                // 패링 교체로 들어온 직후의 첫 공격은 자동 반격(지원 돌격)
                if (Time.time <= _aCounterUntil)
                {
                    _aCounterUntil = -1f;
                    AudioManager.Play(SoundKey.PlayerASupportDash, c.transform.position);
                    return;
                }
                AudioManager.Play(SoundKey.PlayerAttack, c.transform.position);
                if (c.UsesAddForce(step)) AudioManager.Play(SoundKey.PlayerAAttackMove, c.transform.position);
            };
        }
        foreach (var c in All<PlayerAJump>())
        {
            if (!First(c)) continue;
            c.GroundJumped += () => AudioManager.Play(SoundKey.PlayerAJump, c.transform.position);
            c.AirJumped += () => AudioManager.Play(SoundKey.PlayerAJump, c.transform.position);
        }
        foreach (var c in All<PlayerATarget>())
            if (First(c)) c.TargetChanged += target => { if (target != null) AudioManager.Play(SoundKey.PlayerALockOn); };
        foreach (var c in All<PlayerAState>())
        {
            if (!First(c)) continue;
            c.CombatStateChanged += next =>
            {
                if (next == PlayerAState.CombatState.Peace) AudioManager.Play(SoundKey.PlayerACombatExit);
            };
        }
        // 발소리와 착지는 이벤트가 없어 매 프레임 이동 상태를 보는 컴포넌트를 붙인다
        foreach (var c in All<PlayerAMotor>())
            if (First(c) && !c.TryGetComponent<PlayerAMovementSoundHook>(out _)) c.gameObject.AddComponent<PlayerAMovementSoundHook>();
        foreach (var c in All<PlayerBMotor>())
            if (First(c) && !c.TryGetComponent<PlayerBMovementSoundHook>(out _)) c.gameObject.AddComponent<PlayerBMovementSoundHook>();
        foreach (var c in All<PlayerASkill>())
            if (First(c)) c.SkillStarted += () => AudioManager.Play(SoundKey.PlayerSkill, c.transform.position);
        foreach (var c in All<PlayerADodge>())
        {
            if (!First(c)) continue;
            c.DodgeStarted += () => AudioManager.Play(SoundKey.PlayerADodge, c.transform.position);
            // 적의 공격을 실제로 피한 순간에는 확률·간격과 상관없이 회피 음성이 난다 (대시를 시작할 때 이미 나고 있으면 겹치지 않게 둔다)
            c.EvadeJudged += (_, _) =>
            {
                if (!AudioManager.IsPlaying(SoundKey.PlayerADodge)) AudioManager.PlayAlways(SoundKey.PlayerADodge, c.transform.position);
            };
            // 극한 회피 성공 순간 (강화 상태가 시작될 때). 예전에는 후속 모션이 시작될 때였지만 강화 공격이 스킬로 바뀌어 이쪽이 맞다
            c.EmpowerStarted += _ => AudioManager.Play(SoundKey.PlayerAPerfectDodge, c.transform.position);
            c.EmpowerStrikeStarted += () => AudioManager.Play(SoundKey.PlayerEmpowerStrike, c.transform.position);
        }
        foreach (var c in All<PlayerAHurtbox>())
        {
            if (!First(c)) continue;
            c.Blocked += _ => AudioManager.Play(SoundKey.PlayerABlock, c.transform.position);
            c.Damaged += info => AudioManager.Play(
                PlayerAHitReaction.IsHeavyHit(info.Amount) ? SoundKey.PlayerAHeavyDamaged : SoundKey.PlayerADamaged,
                c.transform.position);
        }
        foreach (var c in All<PlayerADeath>())
        {
            if (!First(c)) continue;
            c.Died += () => AudioManager.Play(SoundKey.PlayerADeath, c.transform.position);
            c.Revived += () => AudioManager.Play(SoundKey.PlayerARevive, c.transform.position);
        }
    }

    private void ScanPlayerB()
    {
        foreach (var c in All<PlayerBSwordHitbox>())
            if (First(c)) c.Hit += info => AudioManager.Play(SoundKey.PlayerBHit, info.Point);
        foreach (var c in All<PlayerBActionOwner>())
        {
            if (!First(c)) continue;
            c.ActionChanged += (_, next) =>
            {
                if (next == PlayerBActionType.Dodge) AudioManager.Play(SoundKey.PlayerDodge, c.transform.position);
                // 패링 등장이 끝나고 반격 스킬이 시작되면 그때부터 공격 입력을 지원 돌격으로 본다
                if (next == PlayerBActionType.Skill && _bAwaitingCounterSkill)
                {
                    _bAwaitingCounterSkill = false;
                    _bCounterUntil = Time.time + CounterWindow;
                }
                else if (next != PlayerBActionType.Skill)
                {
                    _bCounterUntil = -1f;
                }
            };
        }
        foreach (var c in All<PlayerBInputHandler>())
        {
            if (!First(c)) continue;
            c.AttackPressed += () =>
            {
                if (Time.time > _bCounterUntil) return;
                _bCounterUntil = -1f;
                AudioManager.Play(SoundKey.SupportDash, c.transform.position);
            };
        }
        foreach (var c in All<PlayerBHurtbox>())
        {
            if (!First(c)) continue;
            c.Evaded += _ => AudioManager.Play(SoundKey.PlayerPerfectDodge, c.transform.position);
            c.Blocked += _ => AudioManager.Play(SoundKey.PlayerBlock, c.transform.position);
            c.Damaged += _ => AudioManager.Play(SoundKey.PlayerDamaged, c.transform.position);
        }
        foreach (var c in All<PlayerBDeath>())
        {
            if (!First(c)) continue;
            c.Died += () => AudioManager.Play(SoundKey.PlayerDeath, c.transform.position);
            c.Revived += () => AudioManager.Play(SoundKey.PlayerRevive, c.transform.position);
        }
    }

    private void ScanParty()
    {
        foreach (var c in All<PartyManager>())
        {
            if (!First(c)) continue;
            c.Switched += (_, next) =>
            {
                _switchedThisFrame = true;
                _switchedToA = next is PlayerAPartyMember;
            };
            c.ParrySwitched += (_, next, _) =>
            {
                _parryThisFrame = true;
                _parryToA = next is PlayerAPartyMember;
                if (next is PlayerBPartyMember) _bAwaitingCounterSkill = true;
                else _aCounterUntil = Time.time + CounterWindow;
            };
        }
    }

    private void ScanEnemies()
    {
        foreach (var c in All<EnemyHealth>())
        {
            if (!First(c)) continue;
            bool elite = c.TryGetComponent<EnemyGroggyGauge>(out _);
            c.OnHealthChanged += _ => AudioManager.Play(SoundKey.EnemyHit, c.transform.position);
            c.OnDied += _ =>
            {
                var key = elite && AudioManager.HasSound(SoundKey.EnemyDeathElite) ? SoundKey.EnemyDeathElite : SoundKey.EnemyDeath;
                AudioManager.Play(key, c.transform.position);
            };
            c.OnBurstRequested += _ => AudioManager.Play(SoundKey.ElementBurst, c.transform.position);
        }
        foreach (var c in All<EnemyPlayerDetector>())
            if (First(c)) c.OnDetected += () => AudioManager.Play(SoundKey.EnemyDetect, c.transform.position);
        foreach (var c in All<EnemyMeleeAttack>())
            if (First(c)) c.OnPhaseChanged += p => OnEnemyPhase(p, c.transform);
        foreach (var c in All<EnemyRangedAttack>())
            if (First(c)) c.OnPhaseChanged += p => OnEnemyPhase(p, c.transform);
        foreach (var c in All<EliteAttack>())
        {
            if (!First(c)) continue;
            c.OnPhaseChanged += p => OnEnemyPhase(p, c.transform);
            if (!IsSquirrel(c)) continue;
            // 단발 근거리는 타격 순간 바로, 콤보·다타 근거리는 타마다 (투사체 타는 LateUpdate에서 걸러 낸다)
            c.OnPhaseChanged += p =>
            {
                if (p == EnemyAttackPhase.Strike && c.CurrentPattern == EliteAttackPattern.Melee && !c.IsMultiHit)
                    AudioManager.Play(SoundKey.SquirrelClaw, c.transform.position);
            };
            c.OnComboPhaseChanged += (_, p) =>
            {
                if (p != EnemyAttackPhase.Strike) return;
                _clawPending = true;
                _clawPoint = c.transform.position;
            };
        }
        foreach (var c in All<EnemyMeleeAttack>())
        {
            if (First(c) && IsSquirrel(c))
                c.OnPhaseChanged += p => { if (p == EnemyAttackPhase.Strike) AudioManager.Play(SoundKey.SquirrelClaw, c.transform.position); };
        }
        foreach (var c in All<EnemyParryReaction>())
            if (First(c)) c.Parried += () => AudioManager.Play(SoundKey.EnemyParried, c.transform.position);
        foreach (var c in All<EnemyDodgeCue>())
            if (First(c)) c.OnCueShown += _ => AudioManager.Play(SoundKey.EnemyAttackCue, c.transform.position);
        // 발소리는 이벤트가 없어 매 프레임 이동 상태를 보는 컴포넌트를 다람쥐에 붙인다
        foreach (var c in All<EnemyChase>())
            if (First(c) && IsSquirrel(c) && !c.TryGetComponent<EnemyFootstepSoundHook>(out _)) c.gameObject.AddComponent<EnemyFootstepSoundHook>();
        ScanBoss();
    }

    private static void PlayDomeOpen()
    {
        AudioManager.Play(SoundKey.BossDomeOpenHit);
        AudioManager.Play(SoundKey.BossDomeOpenSlide);
    }

    private void ScanBoss()
    {
        // 보스 광장 진입: 결계 돔 → 실드 → 광원 일그러짐 → 어둠 → 마법진 3겹
        // 돔이 사라지는 소리는 카메라가 돔 전체가 보이는 자리까지 빠진 뒤 낸다. 카메라 연출이 없으면 돔이 열리기 시작할 때 낸다
        var domeCameras = All<BossBarrierDomeCamera>();
        foreach (var c in domeCameras)
            if (First(c)) c.WideShotReached += PlayDomeOpen;
        foreach (var c in All<BossBarrierDome>())
            if (First(c) && domeCameras.Length == 0) c.OpenStarted += PlayDomeOpen;
        foreach (var c in All<BossBarrierShield>())
        {
            if (!First(c)) continue;
            c.BreakStarted += () => AudioManager.Play(SoundKey.BossShieldBreak);
            // 결계와 상호작용한 순간 필드 BGM을 줄여 끈다
            c.BreakStarted += () => AudioManager.SetBossStage(BossBgmStage.Approach);
        }
        foreach (var c in All<BossBarrierCore>())
        {
            if (!First(c)) continue;
            c.Destabilized += () => AudioManager.Play(SoundKey.BossCoreDistort);
            c.Flared += () => AudioManager.Play(SoundKey.BossCoreFlare);
        }
        foreach (var c in All<BossAppearanceSequence>())
        {
            if (!First(c)) continue;
            c.DarknessStarted += () => AudioManager.Play(SoundKey.BossDarknessSpread);
            c.RuneRingBurst += _ => AudioManager.Play(SoundKey.BossRuneRingBurst);
            // 보스전 BGM: 어둠이 퍼지면 등장 BGM, 전투가 시작되면 지금 페이즈의 BGM
            c.DarknessStarted += () => AudioManager.SetBossStage(BossBgmStage.Intro);
            c.BattleStarted += () => AudioManager.SetBossStage(BossStageOf(FindFirstObjectByType<LusifAttack>()));
        }
        foreach (var c in All<BossDefeatSequence>())
        {
            if (!First(c)) continue;
            c.DarknessCleared += () => { if (AudioManager.BossStage == BossBgmStage.Defeat) AudioManager.SetBossStage(BossBgmStage.None); };
        }

        foreach (var c in All<LusifAttack>())
        {
            if (!First(c)) continue;
            // 보스전 중 페이즈가 바뀌면(체력 복구로 되돌아갈 때 포함) BGM 단계를 맞춘다
            c.OnBossPhaseChanged += _ =>
            {
                if (InBossFight) AudioManager.SetBossStage(BossStageOf(c));
            };
            // 할퀴기: 근거리 1·2의 타격 (접근 돌진은 제외)
            c.OnStrike += (pattern, _) =>
            {
                if (pattern is LusifAttackPattern.Melee1 or LusifAttackPattern.Melee2)
                    AudioManager.Play(SoundKey.BossClaw, c.transform.position);
            };
        }
        foreach (var c in All<LusifPhase2Patterns>())
        {
            if (!First(c)) continue;
            c.OnStep += (step, index) =>
            {
                // 근거리 1의 세 번째 타는 바닥 내리치기(번개 장판이 소리를 낸다)
                if (step == LusifPhase2Step.Melee1Hit && index < 2) AudioManager.Play(SoundKey.BossClaw, c.transform.position);
                else if (step == LusifPhase2Step.Melee1Hit) AudioManager.Play(SoundKey.BossSlam, c.transform.position);
                else if (step == LusifPhase2Step.Melee1Swing) AudioManager.Play(SoundKey.BossSwing, c.transform.position);
                else if (step == LusifPhase2Step.Ranged1Charge) AudioManager.Play(SoundKey.BossLightningGather, c.transform.position);
                else if (step == LusifPhase2Step.LaserCharge) AudioManager.Play(SoundKey.BossLaserCharge, c.transform.position);
                else if (step == LusifPhase2Step.LaserStart) AudioManager.Play(SoundKey.BossLaser, c.transform.position);
                // 레이저가 끝나면 소리도 서서히 멈춘다 (2페이즈 약 1.6초, 3페이즈 강화는 약 0.9초라 길이가 다르다)
                else if (step == LusifPhase2Step.LaserEnd) AudioManager.Stop(SoundKey.BossLaser, 0.15f);
            };
        }
        foreach (var c in All<LusifPhase3Patterns>())
        {
            if (!First(c)) continue;
            c.OnStep += (pattern, step, _) =>
            {
                var pos = c.transform.position;
                if (step == LusifPhase3Step.Hit && pattern is LusifAttackPattern.Phase3Melee1 or LusifAttackPattern.Phase3Melee2)
                    AudioManager.Play(SoundKey.BossClaw, pos);
                else if (step == LusifPhase3Step.Swing) AudioManager.Play(SoundKey.BossSwing, pos);
                else if (step == LusifPhase3Step.Backstep) AudioManager.Play(SoundKey.BossStabDash, pos);
                else if (step == LusifPhase3Step.SlashRelease) AudioManager.Play(SoundKey.BossSlashRelease, pos);
                else if (step == LusifPhase3Step.SpearDeploy) AudioManager.Play(SoundKey.BossSpearDeploy, pos);
            };
        }
        foreach (var c in All<LusifFinalTransition>())
        {
            if (!First(c)) continue;
            c.OnStep += (step, _, _) =>
            {
                var pos = c.transform.position;
                switch (step)
                {
                    case LusifFinalStep.Begin:
                        AudioManager.Play(SoundKey.BossFinalBegin, pos);
                        // 3페이즈 BGM은 최종 전환 연출과 함께 시작한다
                        if (InBossFight) AudioManager.SetBossStage(BossBgmStage.Phase3);
                        break;
                    case LusifFinalStep.Cancel: RevertBossStage(c); break;
                    case LusifFinalStep.AerialAppear: AudioManager.Play(SoundKey.BossAerialCharge, pos); break;
                    case LusifFinalStep.Swing: AudioManager.Play(SoundKey.BossSwing, pos); break;
                    case LusifFinalStep.Release: AudioManager.Play(SoundKey.BossSlashRelease, pos); break;
                    case LusifFinalStep.Slash: AudioManager.Play(SoundKey.BossFinalSlashHit, pos); break;
                    case LusifFinalStep.Land: AudioManager.Play(SoundKey.BossSlam, pos); break;
                }
            };
        }
        foreach (var c in All<LusifStabSequence>())
        {
            if (!First(c)) continue;
            c.OnHiddenChanged += (hidden, _) => { if (hidden) AudioManager.Play(SoundKey.BossVanish, c.transform.position); };
            c.OnStep += (step, _, _) =>
            {
                if (step == LusifStabStep.Dash) AudioManager.Play(SoundKey.BossStabDash, c.transform.position);
                else if (step == LusifStabStep.Stab) AudioManager.Play(SoundKey.BossStab, c.transform.position);
            };
        }
        foreach (var c in All<LusifPhaseTransition>())
        {
            if (!First(c)) continue;
            c.OnStep += (step, _) =>
            {
                switch (step)
                {
                    case LusifPhaseTransitionStep.Begin:
                        AudioManager.Play(SoundKey.BossPhaseBegin, c.transform.position);
                        // 2페이즈 BGM은 전환 연출과 함께 시작한다
                        if (InBossFight) AudioManager.SetBossStage(BossBgmStage.Phase2);
                        break;
                    case LusifPhaseTransitionStep.Charge:
                        AudioManager.Play(SoundKey.BossPhaseCharge, c.transform.position);
                        AudioManager.Play(SoundKey.BossPhaseChargeFlame, c.transform.position);
                        break;
                    // 구체가 떨어지기 시작하면 충전음을 서서히 줄인다. 끊기거나 끝나도 멈춘다
                    case LusifPhaseTransitionStep.Drop:
                        StopCharge(0.6f);
                        break;
                    case LusifPhaseTransitionStep.Blast:
                        StopCharge(0.1f);
                        AudioManager.Play(SoundKey.BossPhaseBlast, c.transform.position);
                        break;
                    case LusifPhaseTransitionStep.End:
                        StopCharge(0.3f);
                        break;
                    case LusifPhaseTransitionStep.Cancel:
                        StopCharge(0.3f);
                        RevertBossStage(c);
                        break;
                }
            };
        }
    }

    private static bool InBossFight => AudioManager.BossStage is BossBgmStage.Phase1 or BossBgmStage.Phase2 or BossBgmStage.Phase3;

    private static BossBgmStage BossStageOf(LusifAttack boss)
    {
        int phase = boss != null ? boss.BossPhase : 1;
        return phase >= 3 ? BossBgmStage.Phase3 : phase == 2 ? BossBgmStage.Phase2 : BossBgmStage.Phase1;
    }

    // 전환 연출이 끊기면(경직 등) 실제 페이즈의 BGM으로 돌아간다. 쓰러져서 끊긴 것이면 웨이브 클리어가 BGM을 정리하므로 그대로 둔다
    private static void RevertBossStage(Component transition)
    {
        if (!InBossFight) return;
        var health = transition.GetComponentInParent<EnemyHealth>();
        if (health != null && health.IsDead) return;
        AudioManager.SetBossStage(BossStageOf(transition.GetComponentInParent<LusifAttack>()));
    }

    private static void StopCharge(float fade)
    {
        AudioManager.Stop(SoundKey.BossPhaseCharge, fade);
        AudioManager.Stop(SoundKey.BossPhaseChargeFlame, fade);
    }

    // 다람쥐 몬스터(Squif 계열)인가. 프리팹 이름으로 가린다
    private static bool IsSquirrel(Component c) => c != null && c.gameObject.name.Contains("Squif");

    private static void OnSpawnRevealed(EnemySpawnReveal reveal) => AudioManager.Play(SoundKey.EnemySpawn, reveal.transform.position);

    private void OnEnemyProjectileLaunched(EnemyProjectile projectile)
    {
        var source = projectile.Source;
        if (source == null) return;
        var pos = projectile.transform.position;

        if (source.TryGetComponent<LusifAttack>(out _)) AudioManager.Play(SoundKey.BossRanged, pos);
        else if (IsSquirrel(source.transform))
        {
            _acornFrame = Time.frameCount;
            AudioManager.Play(SoundKey.SquirrelAcorn, pos);
        }
        else AudioManager.Play(SoundKey.EnemyOrbFire, pos);
    }

    private static void OnEnemyProjectileImpacted(EnemyProjectile projectile, Vector3 point, bool damaged)
    {
        var source = projectile.Source;
        if (source != null && source.TryGetComponent<LusifAttack>(out _)) AudioManager.Play(SoundKey.BossRangedImpact, point);
    }

    // 번개 장판은 천둥소리, 불 장판(불기둥)은 불기둥 소리를 낸다
    private static void OnGroundStrike(LusifGroundStrike strike)
    {
        if (strike.Element == DamageElement.Lightning) AudioManager.Play(SoundKey.LightningStrike, strike.transform.position);
        else if (strike.Element == DamageElement.Fire) AudioManager.Play(SoundKey.BossFirePillar, strike.transform.position);
    }

    private static void OnEnemyPhase(EnemyAttackPhase phase, Transform t)
    {
        if (phase == EnemyAttackPhase.Windup) AudioManager.Play(SoundKey.EnemyWindup, t.position);
        else if (phase == EnemyAttackPhase.Strike) AudioManager.Play(SoundKey.EnemyStrike, t.position);
    }
}
