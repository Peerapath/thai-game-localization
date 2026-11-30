# Unity Mono runtime mod — reference code (X Invader, Unity 2021.3.8 Mono)

Drop-in Thai mod: nothing to run at install, no game file changed. The player copies
`winhttp.dll`, `doorstop_config.ini` and one folder into the game folder. Details: PLAYBOOK 7.7.

| File | What it shows |
|---|---|
| `doorstop_config.ini` | Unity Doorstop 4 config: `target_assembly=<ModFolder>\<Mod>.Loader.dll`. Doorstop's own default points at BepInEx: check it before shipping (`package.py` refuses otherwise). |
| `Loader.cs` | `Doorstop.Entrypoint.Start()` → Cecil reads `Assembly-CSharp.dll`, inserts hook calls at method start (void hook, or "string override: return it if non-null"), `Assembly.Load(bytes)`. Unity then reuses the already-loaded assembly. An `AssemblyResolve` handler finds Cecil and the plugin in the mod folder. On any error it loads nothing, and the game runs unmodded. |
| `Loader.csproj`, `Plugin.csproj` | `net472` + `NoStdLib`, references the **game's own** `mscorlib/System/System.Core` from `<Game>_Data/Managed`. Compiling fails on any API the stripped corlib lacks, instead of crashing at runtime. |
| `CecilCheck.cs` | `cecilcheck <dll> <Managed dir>` lists every corlib member a dll uses that the game's corlib lacks. `cecilcheck fix in.dll out.dll` replaces Cecil's `StrongNameKeyPair.get_PublicKey` call (pop; ldnull) so `ModuleDefinition.Write` works in the game. |
| `ThaiFont.cs` | TMP 3.0 without `CreateFontAsset(path)`: `FontEngine.LoadFontFace` + internal `FontEngine.TryAddGlyphsToTexture` (reflection) → static SDF atlas → TMP_FontAsset, attached first in every fallback list. |
| `FitGuard.cs` | Overflow guard: Thai TMP text that wraps into more lines than written, or a label wider than its box, gets auto-size down to 60%; single words never wrap mid-word; legacy `UI.Text` gets PUA un-baked to plain Thai. |
| `ThaiData.cs` | Loading th.json, plus the `unbake` map (PUA char → original Thai chars). |
| `package.py` | Release laid out as the game folder, leak scan, FILES.txt with SHA-256. |

Ship the Cecil fix as a separate patched `Mono.Cecil.dll` (MIT: state the change in the licence
notice). Ship Doorstop unmodified with the LGPL-2.1 text and a link to the upstream source.
