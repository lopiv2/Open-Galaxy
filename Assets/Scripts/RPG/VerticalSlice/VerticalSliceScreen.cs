using UnityEngine;

// H1 - Trade + mission board screen. It reuses GalaxyModeScreen's MainMenu
// shell/helpers (same prefabs, font, colors and informationRight convention),
// so no second UI dialect is introduced. The state comes from
// VerticalSliceFunctions; every action refreshes this screen in place.
public static class VerticalSliceScreen
{
    public static void Open()
    {
        GalaxyModeScreen.OpenCustom("VerticalSliceScreen", Build);
    }

    private static void Build(GalaxyModeScreen screen)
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

        screen.AddTitle("VERTICAL SLICE — PUESTO COMERCIAL");
        screen.AddNote("Sistema " + slice.systemId + " | Seguridad " +
            (market == null ? 0 : market.safety) + "% | Créditos " + credits);
        screen.AddNote("Reputación — Rebelde: " + rebelStanding + " | Imperio: " + imperialStanding);
        screen.AddNote(string.IsNullOrEmpty(slice.lastEvent) ? "" : slice.lastEvent);

        BuildEscortRow(screen, slice);
        BuildMarketRows(screen, market, profile);

        screen.AddMenuButton("ContentButton02", "Actualizar estado", "Refresca seguridad, precios y misión.", "",
            () => GalaxyModeScreen.Refresh());
        screen.AddMenuButton("ContentButton02", "Volver al menú", "", "",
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
