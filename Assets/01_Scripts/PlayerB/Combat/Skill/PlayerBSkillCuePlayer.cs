using System;
using System.Collections.Generic;
using Enemy;
using UnityEngine;
using Object = UnityEngine.Object;

// 스킬 조각의 "정한 타이밍(At, 조각 진행 %)에 한 번씩 내는 것"을 맡는 도우미 (PlayerBSkill이 new로 만들어 들고 있는다)
//
// 조각 데이터의 칸 4개를 처리한다. 진행도가 At을 넘으면 이번 조각에서 한 번만 실행한다
//   CameraShots → 카메라 샷 바꾸기 (PlayerBSkillCameraFocus)
//   SlowCues    → 시간 느리게·풀기 (PlayerBSkillSlow)
//   AreaHits    → 스킬 중심 주변 원 안의 적에게 피해 (PlayerBSkillAreaDamage, 벽 뒤 차단)
//   Waves       → 검기 날리기 (PlayerBSwordWave)
//   HoldEnemies → 스킬 중심 주변 적 멈추기 (적의 경직 EnemyStateMachine.Stagger)
// 조각이 바뀌면 "이미 낸 것" 기록을 비운다
public class PlayerBSkillCuePlayer
{
    private static readonly Collider[] s_holdBuffer = new Collider[64]; // 멈출 적을 찾을 때 재사용
    private static readonly HashSet<EnemyStateMachine> s_held = new HashSet<EnemyStateMachine>();

    private readonly Transform _body;
    private readonly PlayerBSkillData _skill;
    private readonly PlayerBSkillMove _move;      // 스킬 중심 (구도·범위 피해 기준)
    private readonly PlayerBSkillCameraFocus _camera; // 비어 있으면 샷을 바꾸지 않는다
    private readonly PlayerBSkillSlow _slow;

    private readonly List<int> _shownCameraShots = new List<int>(); // 이번 조각에서 이미 바꾼 카메라 구도 번호
    private readonly List<int> _playedSlowCues = new List<int>();   // 이번 조각에서 이미 낸 슬로우 번호
    private readonly List<int> _playedAreaHits = new List<int>();   // 이번 조각에서 이미 친 범위 피해 번호
    private readonly List<int> _launchedWaves = new List<int>();    // 이번 조각에서 이미 날린 검기 번호
    private readonly List<int> _playedHolds = new List<int>();      // 이번 조각에서 이미 멈춘 번호

    // 범위 타격·검기 피해 배율 (스킬 강화. 1 = 그대로). 스킬이 시전할 때 정한다
    public float DamageScale { get; set; } = 1f;

    // 범위 타격을 친 순간 (극한 회피 강화 공격이 맞는 순간 슬로우를 풀 때)
    public event Action AreaHitPlayed;

    public PlayerBSkillCuePlayer(Transform body, PlayerBSkillData skill, PlayerBSkillMove move, PlayerBSkillCameraFocus camera, PlayerBSkillSlow slow)
    {
        _body = body;
        _skill = skill;
        _move = move;
        _camera = camera;
        _slow = slow;
    }

    // --------------------- 스킬이 부르는 함수 --------------------------------------------

    // 조각이 시작될 때: 기록을 비우고, 시점이 조각 시작 이하인 구도·슬로우는 바로 낸다 (몸 방향이 정해진 뒤)
    public void BeginPiece(PlayerBMotionPiece piece)
    {
        _shownCameraShots.Clear();
        _playedSlowCues.Clear();
        _playedAreaHits.Clear();
        _launchedWaves.Clear();
        _playedHolds.Clear();

        ShowCameraShots(piece, piece.ClipStart);
        PlaySlowCues(piece, piece.ClipStart);
    }

    // 조각 동안 매 프레임: 진행도가 지난 것 중 아직 안 낸 것을 낸다
    public void Update(PlayerBMotionPiece piece, float progress)
    {
        ShowCameraShots(piece, progress);
        PlaySlowCues(piece, progress);
        PlayAreaHits(piece, progress);
        LaunchWaves(piece, progress);
        HoldEnemies(piece, progress);
    }

    // --------------------- 내부 처리 ---------------------------------------------------

    private void ShowCameraShots(PlayerBMotionPiece piece, float progress)
    {
        PlayerBCameraShotCue[] shots = piece.CameraShots;

        if (_camera == null || shots == null) return;

        for (int i = 0; i < shots.Length; i++)
        {
            if (progress < shots[i].At || _shownCameraShots.Contains(i)) continue;

            _shownCameraShots.Add(i);
            _camera.RequestShot(shots[i]);
        }
    }

    private void PlaySlowCues(PlayerBMotionPiece piece, float progress)
    {
        PlayerBSlowCue[] cues = piece.SlowCues;

        if (cues == null) return;

        for (int i = 0; i < cues.Length; i++)
        {
            if (progress < cues[i].At || _playedSlowCues.Contains(i)) continue;

            _playedSlowCues.Add(i);
            _slow.Change(cues[i].Scale, cues[i].BlendTime);
        }
    }

    // 중심 주변 원 안의 적을 한 번씩, 벽 뒤는 빼고 (폭발과 같은 판정). 카메라·시간은 건드리지 않는다
    private void PlayAreaHits(PlayerBMotionPiece piece, float progress)
    {
        PlayerBAreaHitCue[] hits = piece.AreaHits;

        if (hits == null) return;

        for (int i = 0; i < hits.Length; i++)
        {
            if (progress < hits[i].At || _playedAreaHits.Contains(i)) continue;

            _playedAreaHits.Add(i);
            PlayerBSkillAreaDamage.HitCircle(_move.Center, hits[i].Radius, hits[i].Damage * DamageScale, hits[i].ElementAmount, _skill.ExplosionWallMask, _body);
            SpawnAreaEffect(hits[i]);
            AreaHitPlayed?.Invoke();

            if (hits[i].HitFeel != null) GameFeel.Play(hits[i].HitFeel);
        }
    }

    // 범위 타격의 이펙트를 스킬 중심(타겟)에 낸다. 방향은 B가 보는 방향에서 EffectYaw만큼 돌린 쪽
    // 지우는 것은 이펙트가 스스로 한다 (빛줄기 PlayerBSlashLight 등). 스스로 안 지우는 프리팹을 넣으면 남는다
    private void SpawnAreaEffect(PlayerBAreaHitCue hit)
    {
        if (hit.Effect == null) return;

        Vector3 forward = _body.forward;
        forward.y = 0f;

        if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;

        Quaternion rotation = Quaternion.LookRotation(forward.normalized, Vector3.up) * Quaternion.Euler(0f, hit.EffectYaw, 0f);
        Vector3 position = hit.AtTargetBody ? _move.TargetBodyCenter : _move.Center + Vector3.up * hit.EffectHeight;
        GameObject effect = Object.Instantiate(hit.Effect, position, rotation);
        effect.transform.localScale *= hit.EffectScale;
    }

    // B 앞쪽에서 생겨 B가 보는 방향으로 날아간다. 그 뒤로는 검기가 스스로 움직이고 맞힌다
    private void LaunchWaves(PlayerBMotionPiece piece, float progress)
    {
        PlayerBWaveCue[] waves = piece.Waves;

        if (waves == null) return;

        for (int i = 0; i < waves.Length; i++)
        {
            if (progress < waves[i].At || _launchedWaves.Contains(i) || waves[i].Prefab == null) continue;

            _launchedWaves.Add(i);
            waves[i].Launch(_body, DamageScale, _move.Center); // ToCenter면 스킬 중심(타겟) 쪽으로
        }
    }

    // 중심 주변 원 안의 적을 멈춘다 (벽 뒤도 포함: 맞지 않게 하는 보호라서). 한 적에 여러 콜라이더가 있어도 한 번만
    private void HoldEnemies(PlayerBMotionPiece piece, float progress)
    {
        PlayerBHoldEnemiesCue[] holds = piece.HoldEnemies;

        if (holds == null) return;

        for (int i = 0; i < holds.Length; i++)
        {
            if (progress < holds[i].At || _playedHolds.Contains(i)) continue;

            _playedHolds.Add(i);

            int count = Physics.OverlapSphereNonAlloc(_move.Center, holds[i].Radius, s_holdBuffer, ~0, QueryTriggerInteraction.Ignore);
            s_held.Clear();

            for (int k = 0; k < count; k++)
            {
                EnemyStateMachine enemy = s_holdBuffer[k].GetComponentInParent<EnemyStateMachine>();

                if (enemy == null || !s_held.Add(enemy)) continue;

                enemy.Stagger(holds[i].Duration, holds[i].AttackDelay);
            }

            s_held.Clear();
        }
    }
}
