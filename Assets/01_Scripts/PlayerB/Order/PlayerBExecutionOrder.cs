// ---------------------------------------------------------------------------------
// PlayerB 스크립트들이 "한 프레임 안에서 " 실행되는 순서를 한 곳에 모아둔다
//
// 왜 순서가 중요한가?
//  Unity는 매 프레임 모든 스크립트의 Update를 부르는데, 기본적으로는 순서가 정해져 있지 않다
// 
// 그래서 숫자로 순서를 정해준다
// 숫자가 작을수록 먼저 실행된다
//
// 프레임의 흐름
// 카메라 따라가기 -> 입력 읽기 -> 시점 -> 이동 방향 -> 공격, 스킬 -> 실제 이동 -> 몸 회전
//
// 사용 방법 - 클래스 위에 붙인다
// [DefaultExecutionOrder(PlayerBExecutionOrder.Move)]
// ....
// -----------------------------------------------------------------------------------

public static class PlayerBExecutionOrder
{
    public const int CameraFollow = -500; // 카메라 기준점이 B(캐릭터)를 따라감
    public const int Input = -100; // 키보드, 마우스 입력 읽기
    public const int LockOn = -70; // 적 고정 풀림 확인 (시점·공격이 이번 프레임 고정 대상을 읽기 전에)
    public const int Look = -50; // 마우스로 시점 돌리기
    public const int Move = 0; // 입력으로 "어느 방향으로 갈지" 계산
    public const int Attack = 50; // 일반 공격 진행
    public const int AirAttack = 55; // 급강하 베기 진행 (공격 다음: 땅 좌클릭은 공격, 공중 좌클릭은 여기)
    public const int Skill = 60; // 스킬 진행
    public const int SkillCamera = 65; // 스킬 카메라 옮기기 (스킬이 샷, 중심을 정한 뒤)
    public const int Dodge = 70; // 회피 진행
    public const int Hit = 80; // 피격 경직 진행
    public const int Transition = 85; // 교체 퇴장·등장 진행
    public const int Motor = 100; // 계산된 값으로 실제 몸을 움직임
    public const int Rotation = 200; // 이동 방향으로 몸 돌리기
    public const int OcclusionFade = 210; // 카메라를 가린 물체 반투명 (몸·카메라 위치가 정해진 뒤)
}