using System;
using UnityEngine;

public interface IRevivableParty
{
    event Action AllDied;
    void SetControlEnabled(bool enabled);
    void ReviveAt(Vector3 position, float yaw);
}
