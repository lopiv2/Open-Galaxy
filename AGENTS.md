# Agent instructions

- For now, do not create, draft, open, or submit pull requests for this project.
- Do not push changes to `main` (or open pull requests) unless the user explicitly asks to push. Do not push changes to the upstream `MichaelEGA/Open-Galaxy` repository.
- Only change this policy if the user explicitly asks to do so.
- **IMPORTANT**: When creating Unity assets like prefabs, shaders, materials, or scenes, ALWAYS use the Unity MCP tools instead of manually writing YAML files. Use `unityMCP.manage_asset` to create, edit, or import assets properly. Never write raw .prefab files directly with the write tool - this bypasses Unity's asset database and can cause duplicate identifiers and other issues.
- Testing in the editor: whenever possible, use the `GalaxyPlanetTestTool.TestAwingTatooine()` test tool (X-Wing on Tatooine) to validate gameplay instead of manual scene setup.
- Unity verification policy: do NOT verify in Unity (play mode, screenshots, editor checks) unless the user explicitly asks for it — it takes too long. Just implement and compile-check.
- UI style (MainMenu consistency): every screen must look like the MainMenu. Concrete rules:
  - Buttons: instantiate the menu prefabs from `MainMenu.buttons` (`ContentButton02` for options, `GameButton02` for section headers/primary actions, `ContentButton03` for read-only info) and fill `ButtonInfo.buttonName` / `description` / `informationRight` — exactly like `MainMenuFunctions.CreateSubMenuButton` does.
  - Text: white `UnityEngine.UI.Text` with the `TIE-Wing` font (`Assets/Data/fonts/TIE-Wing.ttf`, same font asset the menu prefabs reference), sizes ~14 for names, ~10-11 for descriptions/notes.
  - Button background: the prefabs' gray `(0.47, 0.47, 0.47)` with white highlight; selection is shown via `informationRight` (e.g. `"» ACTUAL"`) and `actual: X` headers — never custom colors, `●/○` prefixes, or other markers.
  - Controls with no menu prefab (e.g. `InputField`, `Dropdown`): build them in code but copy the menu font and colors onto every sub-text/background in code.
  - Prefer compact `Dropdown` rows over long button lists when a screen must stay short: one row per category (`NewDropdownRow`-style: fixed label + expanded dropdown), with the same TIE-Wing/white/gray styling on the closed field and on every template item text/background.
  - 3D previews (e.g. `GalaxyCharacterPreview`): instantiate the real prefab far from the scene, render it with a dedicated camera to a `RenderTexture` on an isolated free layer (30, empty in this project), mask that layer out of every other camera while open (restoring masks on destroy), strip gameplay components (`CharacterController`, footprints, audio) from the instance, and keep the preview container persistent across screen rebuilds.
  - Never restyle a single screen in isolation: when a new dedicated screen is added (e.g. `GalaxyModeScreen`), it must reuse this same style.
