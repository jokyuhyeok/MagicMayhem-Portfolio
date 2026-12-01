namespace Enemy
{
    // EnemyElementGauge.Process가 돌려주는 명중 처리 결과. 호출하는 쪽이 이 값을 보고 피해를 어떻게 적용할지 정한다
    public enum ElementHitResult
    {
        // 값만 올림 (변화 없는 명중 포함). 원래 피해를 적용한다
        Accumulated,
        // 100에 도달해 준비 상태가 됨 (준비 신호는 이미 냈다). 원래 피해를 적용한다
        ReadyReached,
        // 이미 준비 중인 같은 속성 재명중. 게이지는 변하지 않는다. 원래 피해를 적용한다
        SameElementHit,
        // 반대 속성 준비 상태를 폭발시킴. 원래 피해를 적용하지 않고 폭발 요청을 낸다
        BurstTriggered
    }
}
