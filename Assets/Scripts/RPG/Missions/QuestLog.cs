using System;

// M01 - Quest log shell. Data + API + persistence only; the full quest
// framework (objectives, prerequisites, rewards, failure, journal UI) is M05.
// States: "active", "completed", "failed".
[Serializable]
public class QuestLogEntry
{
    public string questId;
    public string title;
    public int stage;
    public string state;
}
