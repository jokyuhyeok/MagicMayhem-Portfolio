using System.Collections.Generic;
using UnityEngine;

// 돌진 뒤 후속 피해 (Q): 돌진 조각의 Path 칸 (PlayerBSkill이 new로 만들어 들고 있는다)
// 돌진이 끝난 순간(Path.At) 조각 시작 자리 → 지금 자리까지의 길을 기억해 두고,
// 간격마다 Path.FollowUpCount번 길 위의 적에게 피해 + 끊기는 연출 (길 이펙트는 PlayerBSkillPathEffects)
// 후속 피해는 돌진마다 따로 남아 다음 돌진이 시작돼도, 스킬이 끝나도 마저 나간다 (스킬이 끊기면 버린다)
public class PlayerBSkillFollowUps
{
    // 남은 후속 피해 한 묶음 (돌진 한 번 = 하나)
    private class Entry
    {
        public PlayerBPathCue Cue;
        public Vector3 GroundStart;  // 지나간 길 (바닥 높이)
        public Vector3 GroundEnd;
        public float DamageScale;    // 그 돌진을 할 때의 강화 피해 배율
        public int Left;             // 남은 횟수
        public float Timer;          // 다음까지 남은 시간
    }

    private readonly Transform _body;
    private readonly PlayerBSkillData _skill;   // 벽 레이어
    private readonly PlayerBSkillMove _move;    // 시전한 땅 높이
    private readonly List<Entry> _entries = new List<Entry>();
    private readonly List<Vector3> _hitPoints = new List<Vector3>(); // 맞은 자리 (재사용)

    private Vector3 _pieceStart;    // 이번 조각이 시작된 자리 (지나간 길의 시작)
    private bool _drawn;            // 이번 조각에서 후속 피해 묶음을 만들었나

    public PlayerBSkillFollowUps(Transform body, PlayerBSkillData skill, PlayerBSkillMove move)
    {
        _body = body;
        _skill = skill;
        _move = move;
    }

    // 조각이 시작될 때: 출발 자리를 기억한다
    public void BeginPiece()
    {
        _pieceStart = _body.position;
        _drawn = false;
    }

    // 조각 진행 중: 돌진이 끝나는 시점이 되면 후속 피해 묶음을 하나 만든다
    public void UpdatePiece(PlayerBMotionPiece piece, float progress, float damageScale)
    {
        PlayerBPathCue path = piece.Path;

        if (path == null || !path.Enabled || _drawn || progress < path.At) return;

        _drawn = true;
        Vector3 end = _body.position;

        if (path.FollowUpCount <= 0) return;

        Entry entry = new Entry();
        entry.Cue = path;
        entry.GroundStart = new Vector3(_pieceStart.x, _move.Center.y, _pieceStart.z);
        entry.GroundEnd = new Vector3(end.x, _move.Center.y, end.z);
        entry.DamageScale = damageScale;
        entry.Left = path.FollowUpCount;
        entry.Timer = path.FirstDelay;
        _entries.Add(entry);
    }

    // 매 프레임 (스킬 중이든 아니든): 간격이 된 묶음마다 한 번씩
    public void Tick(float deltaTime)
    {
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            Entry entry = _entries[i];
            entry.Timer -= deltaTime;

            if (entry.Timer > 0f) continue;

            entry.Left--;
            entry.Timer = entry.Cue.Interval;
            Hit(entry);

            if (entry.Left <= 0) _entries.RemoveAt(i);
        }
    }

    // 스킬이 끊겼을 때: 남은 후속 피해를 버린다
    public void Clear()
    {
        _entries.Clear();
    }

    // 길 위의 적에게 한 번 더: 피해 + 끊기는 연출
    private void Hit(Entry entry)
    {
        PlayerBPathCue path = entry.Cue;

        _hitPoints.Clear();
        PlayerBSkillAreaDamage.HitPath(entry.GroundStart, entry.GroundEnd, path.Radius, path.Damage * entry.DamageScale, path.ElementAmount, _skill.ExplosionWallMask, _body, _hitPoints);

        if (_hitPoints.Count == 0) return;

        if (path.HitFeel != null) GameFeel.Play(path.HitFeel);
    }
}
