# T02 — Spike : API Lua de MAME

| Champ | Valeur |
|---|---|
| Statut | à valider (branche `task/T02-spike-mame-lua`) |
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

- [x] Une capture prototype d'un jeu réel est produite, et sa taille et son contenu sont cohérents (VRAM de 0x8800 mots, palette RAM de 8192 mots).
- [x] Les questions 1 à 7 ont chacune une réponse documentée (« impossible » est une réponse valable, avec l'alternative proposée).
- [ ] La décision sur le plugin existant (remplacer ou renommer) est validée par l'utilisateur. *(proposition ci-dessous, en attente)*

## Notes de passation

### Ce qui a été fait

- Prototype `mame/spike/neosprites_spike/` (`plugin.json`, `init.lua`, `nscap.lua`) : capture `.nscap` (META, VRAM, PALR, REGS, SNAP) par les **éléments de sauvegarde**, dump des 4 régions, sondage de `command.json` (capture, dumpRoms, pause, resume, exit), entrée de menu, raccourci clavier, test d'écriture (Q3). Pilotage par variables d'environnement pour les exécutions sans interface (en-tête de `init.lua`).
- `mame/spike/run.sh` : lance `C:\MameNew\Mame.exe` avec le dossier de travail `mame/spike/.run/` (ignoré par Git) et des **copies** de `mame.ini`/`plugin.ini` (`-inipath ini`) : cfg, nvram, snap, sta, diff, inp, comments et homepath tombent dans `.run`. `-rompath C:\MameNew\roms`, `-pluginspath "<spike>;C:\MameNew\plugins"`.
- Scripts : `validate_nscap.py` (en-tête, chunks, tailles 0x8800/8192 mots, statistiques, extraction du PNG), `compare_regions.py` (régions dumpées vs zips via `-listxml` et CRC, chronométrage du chemin zip), `latency_test.py` (Q7), `checks/` (exploration de l'API, code mémoire de l'ancien plugin, `os.rename`, noms de plugins en double).
- Captures validées sur `pbobblen`, `mslug`, `samsho4`, `lastbld2` (VRAM 69 632 octets = 0x8800 mots, PALR 16 384 octets = 8192 mots, PNG 320×224). Les captures et dumps sont restés dans `.run/` et ont été supprimés ; rien de binaire n'est commité.
- Documentation mise à jour : `reference/capture-format.md` (appels exacts, canal, nom du plugin à valider, mécanique des plugins), `reference/neogeo-hardware.md` §10 (éléments et régions confirmés, décodage de la région sprites brute), README §10 Q4.
- `C:\MameNew` n'a pas été modifié : liste récursive (chemin, taille, date) identique avant et après toutes les exécutions (2 825 entrées).

### Réponses aux questions

1. **Version** : MAME 0.276 (`emu.app_version()` = `"0.276"`, Lua 5.4). Tous les appels retenus ont été lus dans la source au tag `mame0276` (`luaengine*.cpp`) et exécutés. `emu.register_frame_done` n'est pas déprécié ; `emu.register_start/stop/frame` le sont (remplacés par `emu.add_machine_*_notifier`).
2. **Approche de l'ancien plugin : non.** `:spritegen` n'a **aucun** espace d'adresses (`dev:space` n'existe pas), et `read_range(..., 2)` est invalide (largeur en bits : 8/16/32/64). Le code actuel tombe sur la recherche par taille et renvoie **73 728 octets de la ROM L0** (`:spritegen:zoomy`), sans palette (vérifié par `checks/old_plugin_memory.lua`). Les dumps `C:\MameNew\neosprites\mslug\*.bin` (77 824 octets) viennent donc d'une autre version : ils contiennent **0x8800 mots de VRAM + 0x1000 mots de palette (banque active seulement), en big-endian** (dernier mot = couleur de fond : 0x7CCC pour l'écran du BIOS, 0x4110 pour le titre de Metal Slug, comme dans nos captures) ; `000000.bin` est un motif de test (mots croissants). Méthode retenue, sans effet de bord :
   - VRAM : `emu.item(manager.machine.devices[":spritegen"].items["0/m_videoram"]):read_block(0, 0x11000)` ;
   - palettes, 2 banques : élément `0/m_paletteram` du driver `:` (2 × 0x2000), `read_block(0, 0x4000)`. ⚠ `devices[":"].items` est vide quand la description du jeu contient un `/` (bogue de découpage de MAME) : repli par recherche de l'unique élément 2 × 0x2000 via `emu.item(i)`, contrôlé contre `program:read_range(0x400000, 0x401FFF, 16, 2)` (banque active) ;
   - banque active et ombre : `emu.item(devices[":systemlatch"].items["0/m_q"]):read(0)`, bit 7 et bit 0 ;
   - auto-animation, source du fix, modulo/offset : éléments `0/m_auto_animation_speed|disabled|counter|frame_counter`, `0/m_fixed_layer_source`, `0/m_vram_modulo|offset` de `:spritegen`, `:read(0)`.
   - La banque inactive contient de vraies données (3 840 couleurs non nulles sur `mslug` et `samsho4`) : la capturer est utile.
3. **Écriture : oui pour la VRAM, non pour l'affichage des palettes.** `item:write(i, v)` sur `m_videoram` est rendu à la frame suivante (3 878 pixels changés en masquant les sprites), mais le jeu réécrit la VRAM à chaque VBlank : il faut neutraliser ses écritures (tap d'écriture sur `$3C0000–$3DFFFF` qui substitue la valeur courante pour `REG_VRAMRW`, testé). Écrire `m_paletteram` change la RAM mais pas les couleurs affichées ; écrire par le bus du 68000 (`write_u16(0x400000 + 2*i, c)`) met à jour la banque active (écran entièrement modifié). Détails dans `capture-format.md` §5.
4. **Régions** : tags réels `:cslot1:sprites`, `:cslot1:fixed`, `:fixedbios`, `:spritegen:zoomy`. Contenu brut identique aux zips (vérifié octet par octet sur 4 jeux), sprites entrelacés `ROM_LOAD16_BYTE` ; décodage dans `neogeo-hardware.md` §10. Méthode la plus rapide : `region:read(offset, length)` (copie mémoire). **Mesures** sur `lastbld2` (48 Mio, le plus gros jeu non chiffré disponible ; `pulstar` est incomplet) : 0,024 à 0,044 s pour la région sprites écrite sur disque ; `read_u32` en boucle : 13,5 à 15 Mio/s (≈ 3,5 s pour 48 Mio) ; lancement de MAME + dump des 4 régions + sortie ≈ 2,0 s (1,6 s sans dump). Moment du dump : n'importe quand après le premier reset (régions chargées et figées pour une cartouche standard).
5. **Mécanique du plugin** (tout est dans `capture-format.md` §6) : abonnements des notificateurs à conserver (sinon collectés et désinscrits, constaté) ; `register_frame_done` et le notificateur de frame sont appelés aussi en pause ; le reset peut être notifié deux fois ; `emu.register_menu(cb, populate, nom)` ; raccourci par `input:seq_from_tokens` + `input:seq_pressed` avec détection de front ; `os.getenv`, `lfs.mkdir`, `io.open(..., "wb")`, `string.pack` disponibles ; `os.rename` **ne remplace pas** un fichier existant sous Windows ; `screen:snapshot(<chemin absolu>)` fonctionne même avec `-video none` et rend la dernière frame terminée, alors que `screen:pixels()` depuis le notificateur renvoie la frame précédente. Piège : MAME applique la locale, `tostring(0.5)` → `"0,5"`, ce qui casse le JSON (constaté, contourné).
6. **`-pluginspath "<dossier>;C:\MameNew\plugins" -plugin neosprites_spike`** fonctionne sous Windows ; le séparateur `;` est celui de MAME sur toutes les plateformes (lecture de `path_iterator` et `boot.lua`, non testé sous macOS/Linux). Chaque dossier est parcouru récursivement. **Deux plugins du même nom** : les deux sont enregistrés et activés par `plugin.ini` ; `boot.lua` appelle `require(name)` pour chacun, ce qui exécute deux fois le code du premier dossier ; `-noplugin` ne désactive que la première entrée (la seconde exécute quand même le code du premier dossier). Il ne faut donc jamais partager le nom.
7. **Canal : dossier d'échange sondé recommandé.** Latence mesurée à vitesse normale 23–47 ms (première commande 123 ms), fonctionne en pause, portable et robuste. Le tube nommé est propre à Windows dans l'OSD de MAME (le chemin POSIX de l'ancien plugin ne peut pas marcher) et non bloquant avec écritures partielles possibles. Alternative portable si un flux devenait nécessaire : socket TCP `emu.file` (`socket.127.0.0.1:port`).

### Décision Q4

Dump Lua mis en cache comme source principale, lecture des zips en repli limité aux cartouches standard (README §10 Q4). Le dump est quasi instantané et reprend exactement ce que MAME a chargé ; le chemin zip est rapide (0,2 s pour 48 Mio en Python) mais demande un appariement par CRC, la fusion parent/clone/BIOS et la connaissance des drapeaux de chargement que `-listxml` n'expose pas.

### Proposition pour l'ancien plugin `neosprites` (⚠ à valider par l'utilisateur, rien n'a été fait)

- **Recommandé : nommer le nouveau plugin autrement**, par exemple `nsworkshop` : aucun changement dans `C:\MameNew`, cohabitation sans risque. Si validé, T08 crée `mame/plugins/nsworkshop/` et le README §3 (`mame/plugins/neosprites/`) doit être corrigé.
- Alternative : remplacer l'ancien plugin après sauvegarde (modifie `C:\MameNew`, accord explicite requis).
- Dans les deux cas, l'ancien plugin reste activé globalement : il tente d'ouvrir `\\.\pipe\neosprites` toutes les 60 frames (coût négligeable). L'app peut le neutraliser par session avec `-noplugin neosprites`. Le désactiver dans `plugin.ini` relève de l'utilisateur.

### Points ouverts

- Menu et raccourci : non testés interactivement (exécutions sans interface) ; même schéma que les plugins livrés avec MAME.
- Cohérence exacte entre VRAM et `SNAP` (compteur d'auto-animation, effets de raster) : à confirmer par T09.
- Banque de palette inactive en injection : non résolue (le bus n'atteint que la banque active ; `manager.machine.palettes` et `set_pen_color` sont une piste non testée). Suffisant pour un aperçu.
- Cartouches chiffrées (D4) : non examiné si le fix déchiffré est exposé comme région.
- macOS/Linux : non testés (aucune machine disponible).
