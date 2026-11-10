# T02 — Spike : API Lua de MAME

| Champ | Valeur |
|---|---|
| Statut | à faire |
| Dépend de | — (nécessite MAME et des ROM NeoGeo installés localement : **à faire avec l'utilisateur**) |
| Débloque | T04, T08 (et T15) |
| Parallélisable avec | T00, T01, T20 |
| Taille | S |
| Fichiers possédés | `mame/spike/**`, `docs/plan/reference/capture-format.md` (mise à jour), `docs/plan/reference/neogeo-hardware.md` §10 (mise à jour) |

## Objectif

Lever les incertitudes techniques avant d'écrire le plugin définitif. Le résultat est un **compte rendu** et un **script prototype** jetable.

## Environnement connu

- MAME **0.276**, `C:\MameNew\Mame.exe`, `mame.ini` avec `homepath .`, `rompath roms`, `pluginspath plugins`.
- **Travail antérieur à exploiter (sans lui faire confiance aveuglément)** : un plugin expérimental `C:\MameNew\plugins\neosprites\` (`init.lua`, `server.lua`, `neogeo_memory.lua`, `protocol.lua`), activé globalement dans `C:\MameNew\plugin.ini` (`neosprites 1`).
  - Il diffuse VRAM et palettes vers un client via un tube nommé (`\\.\pipe\neosprites`, ouvert avec `emu.file`).
  - Il lit la VRAM par `manager.machine.devices[":spritegen"]:space(0)` (avec des repli par recherche dans les spaces, shares et regions) et `read_range(0, 0x8FFF, 2)`.
  - Il lit les palettes dans l'espace programme du 68000 (`:maincpu`, `$400000–$401FFF`), donc **la banque active seulement**.
  - Des dumps produits par lui existent : `C:\MameNew\neosprites\mslug\00000x.bin` (77 824 octets chacun ; analyser leur structure pour savoir ce que ces appels renvoient réellement).
- **Méthodes éprouvées sur MAME 0.276** dans `C:\GitProjects\NeoBubbleMan\tools\` (lecture seule) :
  - `vram_dump.lua` lit la VRAM via les registres du LSPC dans l'espace programme du 68000 (`REG_VRAMMOD $3C0004 = 0`, `REG_VRAMADDR $3C0000`, `REG_VRAMRW $3C0002`) et les palettes à `$400000`, avec `emu.add_machine_frame_notifier` et `manager.machine:exit()`. ⚠ Écrire dans les registres du LSPC modifie l'état du jeu : acceptable pour un dump avant de quitter, à éviter pour une capture en cours de partie (sauvegarder et restaurer l'adresse et le modulo, ou préférer un accès direct à la VRAM) ;
  - `test.lua`, `load.lua` et `mame.ps1` : exécution sans interface, `install_read_tap`/`install_write_tap`, `manager.machine.video:snapshot()`, lancement scripté de MAME.
- **Conflit de nom** : notre plugin s'appelle aussi `neosprites`. Ne **rien modifier ni supprimer** dans `C:\MameNew` sans l'accord de l'utilisateur. Proposer soit de remplacer l'ancien plugin (après sauvegarde), soit de nommer le nouveau différemment, et noter la décision dans `capture-format.md`.

## Questions à trancher

1. **Version de MAME** : 0.276 (cf. ci-dessus). Vérifier que les appels retenus sont documentés pour cette version.
2. L'approche du plugin existant (space de `:spritegen` + espace du 68000) donne-t-elle **toute** la VRAM et **les deux banques** de palettes ? Sinon, comment lire depuis Lua les **éléments de sauvegarde** d'un composant : `m_videoram` de `:spritegen`, `m_paletteram` et `m_palette_bank` du driver, registres d'auto-animation, `m_fixed_layer_source`. Pistes : `manager.machine.devices[":spritegen"]`, `device.items` / `emu.item(...)`, `item:read(i)` / `item:read_block(offset, count)`. Donner les appels exacts qui fonctionnent.
3. Peut-on **écrire** ces éléments (`item:write`) pour l'injection (T15) ? Les modifications sont-elles prises en compte au rendu suivant ?
4. Lire les **régions mémoire** : `manager.machine.memory.regions[":sprites"]`, `":fixed"`, `":fixedbios"`, `":zoomy"`. Le contenu correspond-il au format attendu (cf. `neogeo-hardware.md` §8) ? Mesurer le **temps de dump** de la région sprites d'un gros jeu (par ex. 64 Mio) avec la méthode de lecture la plus rapide disponible (`read_u32` en boucle, lecture par blocs, etc.).
5. Mécanismes du plugin : structure `plugin.json`/`init.lua`, `emu.register_frame_done` (ou équivalent actuel), ajout d'une entrée au menu des plugins, raccourci clavier (lecture d'un `input_seq` ou d'une touche), `os.getenv`, écriture de fichiers binaires (`io.open(..., "wb")`, `string.pack`), renommage atomique (`os.rename`), capture d'écran (`manager.machine.video:snapshot()` ou `screen:snapshot(path)`).
6. Le lancement avec `-pluginspath "<dossier>;plugins" -plugin neosprites` fonctionne-t-il sous Windows (et en théorie sous macOS/Linux avec `;` comme séparateur) ? Comment se comporte-t-il si un plugin du même nom existe déjà dans `plugins/` ?
7. Canal de communication : comparer le **dossier d'échange sondé** (contrat actuel) au **tube nommé** du plugin existant (latence, robustesse, portabilité macOS/Linux). Recommander l'un des deux et mettre à jour `capture-format.md`.

## Livrables

- `mame/spike/neosprites_spike/` : prototype qui écrit un `.nscap` minimal (VRAM + palettes + registres) et qui dump une région.
- Compte rendu dans les notes de passation, avec les **appels Lua exacts** et les mesures de temps.
- Mise à jour de `reference/capture-format.md` (noms d'API, ajustements du format) et de `reference/neogeo-hardware.md` §10.
- **Décision Q4** (stratégie ROM) : dump Lua ou zips, à partir des mesures. Reporter la décision dans le README, §10.

## Critères d'acceptation

- [ ] Une capture prototype d'un jeu réel est produite, et sa taille et son contenu sont cohérents (VRAM de 0x8800 mots, palette RAM de 8192 mots).
- [ ] Les questions 1 à 7 ont chacune une réponse documentée (« impossible » est une réponse valable, avec l'alternative proposée).
- [ ] La décision sur le plugin existant (remplacer ou renommer) est validée par l'utilisateur.

## Notes de passation

_(à remplir par l'agent)_
