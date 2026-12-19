using UnityEngine;

// H1 - Trade + mission board screen. It reuses GalaxyModeScreen's MainMenu
// shell/helpers (same prefabs, font, colors and informationRight convention),
// so no second UI dialect is introduced. Full view is the MainMenu test
// entry; Merchant / MissionGiver are the in-world NPC views (no MainMenu).
public static class VerticalSliceScreen
{
    public enum View
    {
        Full,
        Merchant,
        MissionGiver
    }

    public static void Open()
    {
        GalaxyModeScreen.OpenCustom("VerticalSliceScreen", BuildFull);
    }

    public static void OpenMerchant(NpcType npc)
    {
        GalaxyModeScreen.OpenWorldCustom("VerticalSliceScreen",
            screen => Build(screen, View.Merchant, npc));
    }

    public static void OpenMissionGiver(NpcType npc)
    {
        GalaxyModeScreen.OpenWorldCustom("VerticalSliceScreen",
            screen => Build(screen, View.MissionGiver, npc));
    }

    private static void BuildFull(GalaxyModeScreen screen)
    {
        Build(screen, View.Full, null);
    }

    private static void Build(GalaxyModeScreen screen, View view, NpcType npc)
    {
        VerticalSliceState slice = VerticalSliceFunctions.State;
        if (screen == null || slice == null)
            return;

        PlayerProfile.Ensure();
        PlayerProfile profile = PlayerProfile.Instance;
        int credits = profile == null ? 0 : profile.credits;
        MarketState market = slice.market;
        int rebelStanding = ReputationFunctions.GetStanding(profile, "rebel");
        int imperialStanding = ReputationFunctions.GetStanding(profile, "imperial");

        string title = "VERTICAL SLICE — PUESTO COMERCIAL";
        if (view == View.Merchant && npc != null)
            title = npc.displayName.ToUpper() + " — COMERCIANTE";
        else if (view == View.MissionGiver && npc != null)
            title = npc.displayName.ToUpper() + " — OFERTAS DE ESCOLTA";

        screen.AddTitle(title);

        if (npc != null && string.IsNullOrEmpty(npc.greeting) == false)
            screen.AddNote(npc.greeting);

        screen.AddNote("Sistema " + slice.systemId + " | Seguridad " +
            (market == null ? 0 : market.safety) + "% | Créditos " + credits);
        screen.AddNote("Reputación — Rebelde: " + rebelStanding + " | Imperio: " + imperialStanding);
        screen.AddNote(string.IsNullOrEmpty(slice.lastEvent) ? "" : slice.lastEvent);

        if (view != View.Merchant)
            BuildEscortRow(screen, slice);

        if (view != View.MissionGiver)
            BuildMarketRows(screen, market, profile);

        screen.AddMenuButton("ContentButton02", "Actualizar estado", "Refresca seguridad, precios y misión.", "",
            () => GalaxyModeScreen.Refresh());

        string closeLabel = view == View.Full ? "Volver al menú" : "Cerrar";
        screen.AddMenuButton("ContentButton02", closeLabel, "", "",
            () => GalaxyModeScreen.Close());
    }

    private static void BuildEscortRow(GalaxyModeScreen screen, VerticalSliceState slice)
    {
        EscortState escort = slice.escort;
        if (escort == null)
            return;

        if (escort.IsActive())
        {
            screen.AddNote("Escolta ACTIVA — convoy " + escort.convoyId + " | Llegada en " + escort.ticksRemaining +
                " ciclos | Amenaza " + (escort.pirateActive ? "ACTIVA" : "sin detectar") +
                " | Cliente " + escort.clientFaction);
            return;
        }

        if (escort.IsValidOffer())
        {
            screen.AddMenuButton("GameButton02",
                "Escolta — convoy minero",
                "Acepta la escolta; los piratas atacan la ruta y afectan oferta, precios y reputación.",
                "actual: " + escort.state,
                () =>
                {
                    if (EscortFunctions.Accept())
                        GalaxyModeScreen.Refresh();
                });
            return;
        }

        screen.AddNote("Escolta " + escort.state + " — inicia una nueva partida para repetir el escenario.");
    }

    private static void BuildMarketRows(GalaxyModeScreen screen, MarketState market, PlayerProfile profile)
    {
        if (market == null || market.resources == null)
            return;

        for (int i = 0; i < market.resources.Length; i++)
        {
            MarketResourceEntry entry = market.resources[i];
            if (entry == null)
                continue;

            string itemId = entry.itemId;
            int owned = InventoryFunctions.GetCount(profile, itemId);
            GameObject row = screen.AddRow();
            screen.AddRowLabel(row, entry.label + "  inv " + owned + "  st " + entry.stock + "  cr " + entry.price);
            screen.AddRowButton(row, "Comprar 1", () =>
            {
                MarketFunctions.Buy(itemId, 1);
                GalaxyModeScreen.Refresh();
            });
            screen.AddRowButton(row, "Vender 1", () =>
            {
                MarketFunctions.Sell(itemId, 1);
                GalaxyModeScreen.Refresh();
            });
        }
    }
}
