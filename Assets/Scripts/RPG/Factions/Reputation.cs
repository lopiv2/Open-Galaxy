using System;

// M01 - Reputation shell. Standing map only (-100 hostile .. +100 allied,
// 0 neutral). Thresholds, NPC reactions, access gating and mission effects
// are M06; this file's API (Get/Add/Set, clamped, persisted) is final.
[Serializable]
public class ReputationEntry
{
    public string faction;
    public int standing;
}
