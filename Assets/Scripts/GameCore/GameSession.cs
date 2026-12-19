using UnityEngine;

// H2 - Game Core. Single state holder for the run. Created once per play
// session (BeforeSceneLoad), survives scene changes, and is the ONLY owner of
// authoritative state, clock and domain-event bus. Logic lives in
// GameSessionFunctions; gameplay never caches static references to this object.
//
// Lifecycle:
//   Bootstrap -> Ensure() -> Awake() [DontDestroyOnLoad]
//   Update() feeds unscaled frame time to GameClock and emits ordered ticks
//   Shutdown() -> clears handlers, drops the singleton, destroys the GameObject
//   OnDestroy() is a safety net for domain reload / scene teardown
[DefaultExecutionOrder(-100)]
public class GameSession : MonoBehaviour
{
    public static GameSession Current { get; private set; }

    public GameState State = new GameState();
    public GameClock Clock = new GameClock();
    public GameEventBus Events = new GameEventBus();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    public static void Bootstrap()
    {
        Ensure();
    }

    public static void Ensure()
    {
        if (Current != null)
            return;

        GameObject go = new GameObject("GameSession");
        DontDestroyOnLoad(go);
        Current = go.AddComponent<GameSession>();
    }

    public static void Shutdown()
    {
        if (Current == null)
            return;

        GameSession session = Current;
        Current = null;
        session.Events.Clear();
        Destroy(session.gameObject);
    }

    private void Awake()
    {
        if (Current != null && Current != this)
        {
            Destroy(gameObject);
            return;
        }

        Current = this;
        DontDestroyOnLoad(gameObject);
    }

    private void Update()
    {
        // Unscaled on purpose: MissionFunctions sets Time.timeScale = 0 while
        // queuing messages/hyperspace. World time must follow its own pause flag.
        int ticks = Clock.Advance(Time.unscaledDeltaTime);
        for (int i = 0; i < ticks; i++)
        {
            Events.Emit(GameEventId.Tick, Clock.tick.ToString(), Clock.gameTimeSeconds, Clock.tick);
        }
    }

    private void OnDestroy()
    {
        if (Current != this)
            return;

        Events.Clear();
        Current = null;
    }
}
