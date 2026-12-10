using System;
using System.Collections.Generic;
using UnityEngine;

// M01 - Quest log shell (see QuestLog.cs). No objectives/rewards yet; those
// arrive with the M05 framework, which extends these entry shapes instead of
// replacing them.
public static class QuestLogFunctions
{
    public const string StateActive = "active";
    public const string StateCompleted = "completed";
    public const string StateFailed = "failed";

    public static List<QuestLogEntry> GetActiveQuests(PlayerProfile profile)
    {
        List<QuestLogEntry> result = new List<QuestLogEntry>();
        if (profile == null || profile.quests == null)
            return result;

        foreach (QuestLogEntry quest in profile.quests)
        {
            if (quest != null && string.Equals(quest.state, StateActive, StringComparison.OrdinalIgnoreCase))
                result.Add(quest);
        }

        return result;
    }

    public static QuestLogEntry FindQuest(PlayerProfile profile, string questId)
    {
        if (profile == null || profile.quests == null || string.IsNullOrEmpty(questId))
            return null;

        string key = questId.Trim().ToLowerInvariant();
        foreach (QuestLogEntry quest in profile.quests)
        {
            if (quest != null && string.Equals(quest.questId, key, StringComparison.OrdinalIgnoreCase))
                return quest;
        }

        return null;
    }

    public static bool AddQuest(PlayerProfile profile, string questId, string title)
    {
        if (profile == null || string.IsNullOrEmpty(questId))
            return false;

        if (FindQuest(profile, questId) != null)
            return false;

        List<QuestLogEntry> quests = new List<QuestLogEntry>(profile.quests ?? new QuestLogEntry[0]);
        QuestLogEntry entry = new QuestLogEntry();
        entry.questId = questId.Trim().ToLowerInvariant();
        entry.title = string.IsNullOrEmpty(title) ? entry.questId : title;
        entry.stage = 0;
        entry.state = StateActive;
        quests.Add(entry);
        profile.quests = quests.ToArray();

        RPGEventBus.Emit("quest_updated", entry.questId);
        return true;
    }

    public static bool AdvanceStage(PlayerProfile profile, string questId, int stage)
    {
        QuestLogEntry quest = FindQuest(profile, questId);
        if (quest == null || string.Equals(quest.state, StateActive, StringComparison.OrdinalIgnoreCase) == false)
            return false;

        quest.stage = Math.Max(0, stage);
        RPGEventBus.Emit("quest_updated", quest.questId);
        return true;
    }

    public static bool CompleteQuest(PlayerProfile profile, string questId)
    {
        return SetQuestState(profile, questId, StateCompleted);
    }

    public static bool FailQuest(PlayerProfile profile, string questId)
    {
        return SetQuestState(profile, questId, StateFailed);
    }

    private static bool SetQuestState(PlayerProfile profile, string questId, string state)
    {
        QuestLogEntry quest = FindQuest(profile, questId);
        if (quest == null || string.Equals(quest.state, StateActive, StringComparison.OrdinalIgnoreCase) == false)
            return false;

        quest.state = state;
        RPGEventBus.Emit("quest_updated", quest.questId);

        try { HudFunctions.AddToMissionLog("Misi\u00f3n " + (state == StateCompleted ? "completada" : "fallida") + ": " + quest.title); }
        catch (Exception) { }

        return true;
    }

    // Save hygiene: drop blank ids, normalize states.
    public static QuestLogEntry[] CleanQuests(QuestLogEntry[] quests)
    {
        if (quests == null)
            return new QuestLogEntry[0];

        List<QuestLogEntry> clean = new List<QuestLogEntry>(quests.Length);
        foreach (QuestLogEntry quest in quests)
        {
            if (quest == null || string.IsNullOrEmpty(quest.questId))
                continue;

            QuestLogEntry copy = new QuestLogEntry();
            copy.questId = quest.questId.Trim().ToLowerInvariant();
            copy.title = string.IsNullOrEmpty(quest.title) ? copy.questId : quest.title;
            copy.stage = Math.Max(0, quest.stage);
            copy.state = NormalizeState(quest.state);
            clean.Add(copy);
        }

        return clean.ToArray();
    }

    private static string NormalizeState(string state)
    {
        if (string.Equals(state, StateCompleted, StringComparison.OrdinalIgnoreCase))
            return StateCompleted;
        if (string.Equals(state, StateFailed, StringComparison.OrdinalIgnoreCase))
            return StateFailed;
        return StateActive;
    }
}
