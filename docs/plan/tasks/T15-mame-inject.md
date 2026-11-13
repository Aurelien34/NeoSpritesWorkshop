# T15 — Aperçu : injection du projet dans MAME

| Champ | Valeur |
|---|---|
| Statut | terminé (test manuel non fait : mergé sur décision de l'utilisateur le 2026-11-13, test à faire plus tard) |
| Dépend de | T12, T14 (et la réponse de T02 sur l'écriture des éléments) |
| Débloque | — |
| Parallélisable avec | T22, T24, T27 |
| Taille | S |
| Fichiers possédés | `mame/plugins/nsworkshop/inject.lua`, `src/NeoGeo.Mame/Inject/**`, `tests/NeoGeo.Mame.Tests/Inject/**` (plus une modification minimale de `mame/plugins/nsworkshop/init.lua`, qui appartient à T08, pour router la commande `inject`) |

## Objectif

Remplacer l'ancienne fonction cachée `InjectProjetInSaveState` (chemin codé en dur) : afficher la scène du projet **dans MAME en cours d'exécution**, sur le vrai rendu, pour validation.

## Spécification

1. Côté app : `VramBuilder` (T12) → fichier `inject.bin` (même structure de chunks que `.nscap` : `VRAM` partielle ou complète, `PALR`, `REGS`) dans le dossier d'échange, puis commande `inject`.
2. Côté plugin : met MAME en pause, écrit VRAM et palettes (les deux banques, comme l'ancien outil) via les éléments de sauvegarde, puis rafraîchit l'affichage. Option « figer » : réécrire à chaque frame tant que l'utilisateur ne relâche pas, car le jeu écrase la VRAM.
3. Si l'écriture n'est pas possible (cf. T02), solution de repli à documenter : savestate modifiée, ou abandon de la fonctionnalité avec l'accord de l'utilisateur.

## Critères d'acceptation

- [ ] Test manuel : une scène d'exemple s'affiche dans MAME identique à l'aperçu de l'app. *(à faire par l'utilisateur, liste ci-dessous ; équivalent automatique : VRAM, deux banques de palettes et registres capturés dans MAME identiques à `VramBuilder`)*
- [x] Test unitaire de la sérialisation de `inject.bin`.

## Notes de passation

> **2026-11-13, test manuel de l'utilisateur** : tout fonctionne sauf l'étape 5 (« Release injection ») : l'écran du jeu ne revenait pas. Cause : `release` réécrivait l'instantané pris avant la première injection, alors que le jeu (pbobblen) n'écrit que ce qui change ; il croyait son écran courant déjà dessiné. Correction (`inject.lua`) : les taps enregistrent les écritures bloquées du jeu (VRAM, deux banques de palettes, vitesse et arrêt de l'auto-animation de `REG_LSPCMODE`) et `release { restore: true }` réécrit l'instantané **puis** ces écritures ; la reprise d'une injection `once` rend aussi l'affichage au jeu (avant : sans restauration). `capture-format.md` §7 mis à jour. Tests `Inject` verts (dont MAME réel) ; **étape 5 à revérifier par l'utilisateur**.
>
> **2026-11-13** : mergé dans `main` sans le test manuel (l'utilisateur ne pouvait pas tester ; décision de l'utilisateur). La liste de contrôle ci-dessous reste à dérouler.

### Fait (2026-11-12, agent Opus 5.5)

- **Format `inject.bin`** (documenté dans `capture-format.md` §7) : même conteneur que `.nscap`, magic `NSINJCT\0`, chunks facultatifs `VRAM` (complète) ou `VRMP` (plages), `PALR` (2 banques) ou `PALP` (plages), `REGS` (JSON : `autoAnimSpeed`, `autoAnimDisabled`, `fixedLayerSource` ; les autres registres sont l'état du jeu et ne sont jamais injectés).
- **C#** `src/NeoGeo.Mame/Inject/` (API dans README §3) : `InjectionData`/`WordRange`/`InjectionRegisters`, `InjectFile` (écriture atomique, lecture pour les tests), `InjectionBuilder.FromScene` (via `VramBuilder`, même image que l'aperçu) et `FromVideoState` avec `InjectionContent` (Sprites, Fix, Palettes, Registers ; `All` = VRAM complète), **banque active copiée dans les deux banques** ; extensions `PluginChannel.InjectAsync(data, freeze)`, `ReleaseInjectionAsync(restore)`, `ReadInjectionState()`.
- **Plugin** `mame/plugins/nsworkshop/inject.lua` + routage dans `init.lua` : commandes `inject { file, freeze }` et `release { restore }`, objet `inject` dans `status.json`, entrée de menu « Release injection ». VRAM par l'élément `m_videoram` ; palettes par le bus (`$400000`) pour les **deux banques**, en sélectionnant chaque banque par le latch système (`$3A000F` = banque 0, `$3A001F` = banque 1, vérifié en relisant `m_q`) puis en rétablissant celle du jeu (résout le point ouvert de T02) ; taps d'écriture qui neutralisent `REG_VRAMRW` et la palette RAM, et imposent les bits d'auto-animation de `REG_LSPCMODE` ; registres réappliqués à chaque frame ; `emu.step()` si la machine est en pause pour que l'écran montre l'injection. `freeze: false` = pause sur l'image, rendue au jeu à la reprise. `release` restaure par défaut la VRAM, les palettes et les registres d'avant la première injection.
- **Tests** (`tests/NeoGeo.Mame.Tests/Inject/`, 14 dont 1 manuel sauté) : sérialisation (octets, plages, erreurs, atomicité), builder (contenus, deux banques, scène legacy `back_puzzle.ngp`), canal simulé, et `RealMame_InjectFreezeCaptureAndRelease` (MAME 0.276 réel, `pbobblen`, `-video none`) : trois captures en mode figé ≈ 1,5 s de jeu → VRAM (`$0000–$85FF`), deux banques et registres identiques à `VramBuilder` ; `release` ; mode `once` (pause, capture identique, reprise → fin) ; injection partielle du fix seul (`VRMP`).
- Total solution : 947 tests verts (Core 672, Mame 61 dont 1 sauté, App 196, Cli 18).

### Écarts et exceptions

- **« Réécrire à chaque frame »** remplacé par des taps d'écriture (méthode validée par T02) : le jeu écrit pendant le VBlank, après le notificateur de fin de frame, une réécriture par frame serait donc écrasée avant l'affichage. Seuls les registres sont réappliqués à chaque frame.
- **`init.lua`** (T08) : en plus du routage, `status.json` est republié quand l'état de pause change (nécessaire pour voir la pause revenue après `emu.step()`), objet `inject` dans le statut, entrée de menu. Le petit `find_item` de `capture.lua` est dupliqué dans `inject.lua` pour ne pas toucher `capture.lua`.
- **Docs hors fiche** : `capture-format.md` (commandes `inject`/`release`, statut `inject`, menu, nouveau §7) et README §3 (API `NeoGeo.Mame.Inject`).
- `$8600–$87FF` (listes de sprites) est réécrit par le LSPC émulé : la valeur injectée n'y tient pas (sans effet visible), le test l'exclut.

### Points ouverts

- **Branchement dans l'app (tâche ultérieure, T23 ou dédiée ; non écrit ici)** : dans `CaptureMameService` (T22), exposer la session courante (`PluginChannel? Channel`, `string? RunningGame`) ; dans l'éditeur de scène, commande « Aperçu dans MAME » (activée si MAME tourne) : `var data = InjectionBuilder.FromScene(project, scene.Id, InjectionContent.All, null, diags)` puis `await channel.InjectAsync(data, freeze: true)` hors thread UI, diagnostics NSE010–NSE013 affichés ; avertir si `RunningGame` ≠ `project.GameCode` (tuiles d'un autre jeu) ; commande « Relâcher » → `ReleaseInjectionAsync(restore: true)` ; état du bouton par `channel.ReadInjectionState()` sur `StatusChanged` (l'injection peut aussi être relâchée depuis le menu MAME). Option « figer » : `freeze: false` = MAME en pause sur l'image.
- Comparaison pixel à pixel du rendu MAME et de l'aperçu non automatisée (dépend de la cohérence VRAM/SNAP, point ouvert de T09) : test manuel ci-dessous.
- Le menu « Release injection » et l'affichage fenêtré ne sont pas testés automatiquement (exécutions `-video none`).
- La capture (touche « * ») pendant une injection capture l'image injectée (comportement attendu, à connaître).

### Test manuel (MAME réel, fenêtré)

1. PowerShell à la racine du worktree : `$env:NSW_INJECT_MANUAL = "1"` (ou le chemin d'un `.ngp`/projet v2 ; défaut `tests/data/legacy/back_puzzle.ngp`), facultatif `$env:NSW_INJECT_GAME = "pbobblen"`, puis `dotnet test src/NeoSpritesWorkshop.sln --filter ManualInjection --logger "console;verbosity=detailed"`.
2. MAME s'ouvre sur le jeu (rien n'est écrit dans `C:\MameNew` : `-noreadconfig`, dossier de travail `%TEMP%\nsw-inject-manual`) ; après ≈ 8 s la scène s'affiche et reste figée alors que le jeu tourne (son, démo).
3. Ouvrir `%TEMP%\nsw-inject-manual\preview.png` (aperçu de l'app, `LspcRenderer`) : l'écran de MAME doit être identique (couleurs, positions, fix, fond).
4. Pause (P) puis reprise : l'image reste.
5. Tab > Plugin Options > NeoSprites Workshop > « Release injection » : l'écran du jeu revient (restauré, puis redessiné par le jeu) ; le menu indique `none`.
6. Fermer MAME : le test se termine (au plus 10 min sinon).

> **Prérequis relevé le 2026-11-11** : corriger d'abord `VramBuilder` (sprite 0 à garer hors écran, `SCB4 = $BE00`), voir la fiche T12.
