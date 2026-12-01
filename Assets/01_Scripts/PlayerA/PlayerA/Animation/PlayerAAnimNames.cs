using UnityEngine;

// Animator 상태/레이어/파라미터 이름 하나와 그 해시. 문자열은 여기서 한 번만 해시로 바꾼다
public readonly struct AnimatorName
{
    public readonly string Name;
    public readonly int Hash;

    public AnimatorName(string name)
    {
        Name = name;
        Hash = Animator.StringToHash(name);
    }

    public override string ToString() => Name;
}

// PlayerA 코드가 Animator Controller에 기대하는 이름을 전부 모아 둔 곳.
// Animator에서 상태/레이어/파라미터 이름을 바꾸면 여기만 고치면 된다.
// 플레이 시작 때 PlayerAAnimController가 실제 Controller와 대조해서 빠진 이름을 경고한다.
// (공격 콤보의 상태 이름은 스텝마다 다른 데이터라 PlayerAAttack의 Inspector에 그대로 둔다)
public static class PlayerAAnimNames
{
    public static class Layer
    {
        public static readonly AnimatorName Base = new AnimatorName("Base Layer");
        // 전투 종료 상체 모션 (PlayerACombatExitLayer)
        public static readonly AnimatorName UpperBody = new AnimatorName("UpperBody");
        // 전투 중 상체 조준 (PlayerAAimLayer)
        public static readonly AnimatorName Aim = new AnimatorName("Aim");
    }

    public static class State
    {
        // 기본 레이어
        public static readonly AnimatorName NormalLocomotion = new AnimatorName("NormalLocomotion");
        public static readonly AnimatorName CombatLocomotion = new AnimatorName("CombatLocomotion");
        public static readonly AnimatorName DoubleJump = new AnimatorName("DoubleJump");
        public static readonly AnimatorName Dead = new AnimatorName("Dead");

        // UpperBody 레이어
        public static readonly AnimatorName CombatExit = new AnimatorName("CombatExit");
    }

    public static class Param
    {
        public static readonly AnimatorName Speed = new AnimatorName("Speed");
        public static readonly AnimatorName Grounded = new AnimatorName("Grounded");
        public static readonly AnimatorName VerticalSpeed = new AnimatorName("VerticalSpeed");
        public static readonly AnimatorName InCombat = new AnimatorName("InCombat");
        public static readonly AnimatorName Dodge = new AnimatorName("Dodge");
        public static readonly AnimatorName DodgeForward = new AnimatorName("DodgeForward");
        public static readonly AnimatorName DodgeX = new AnimatorName("DodgeX");
        public static readonly AnimatorName DodgeY = new AnimatorName("DodgeY");
        public static readonly AnimatorName AimX = new AnimatorName("AimX");
        public static readonly AnimatorName AimY = new AnimatorName("AimY");

        // 코드가 쓰는 파라미터 전체 (시작할 때 검사용)
        public static readonly AnimatorName[] All =
        {
            Speed, Grounded, VerticalSpeed, InCombat,
            Dodge, DodgeForward, DodgeX, DodgeY,
            AimX, AimY
        };
    }
}
