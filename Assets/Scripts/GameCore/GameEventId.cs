using System;

// H2 - Game Core. Domain event ids. Lowercase snake_case, same convention as
// RPGEventBus. Gameplay emits through GameSessionFunctions.Emit and handlers
// subscribe through GameSessionFunctions.Subscribe; this class has no RPG
// dependency and never holds handlers itself.
public static class GameEventId
{
    public const string Tick = "game_tick";
    public const string PlayerEnteredSystem = "player_entered_system";
    public const string FleetDeparted = "fleet_departed";
    public const string TradeCompleted = "trade_completed";
    public const string FactionRelationChanged = "faction_relation_changed";
    public const string MissionStateChanged = "mission_state_changed";
    public const string ClockPaused = "clock_paused";
    public const string ClockResumed = "clock_resumed";
    public const string OfflineAdvanced = "offline_advanced";
    public const string StateRestored = "state_restored";
}
