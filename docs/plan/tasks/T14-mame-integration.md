# T14 — Intégration MAME (jeux, lancement, canal de commandes)

| Champ | Valeur |
|---|---|
| Statut | à faire |
| Dépend de | T04, T08 |
| Débloque | T15, T22, T28 |
| Parallélisable avec | T09, T12, T13, T23 |
| Taille | M |
| Fichiers possédés | `src/NeoGeo.Mame/**`, `tests/NeoGeo.Mame.Tests/**` |

## Objectif

Tout ce qui touche au processus MAME et au système de fichiers MAME, derrière une API testable et utilisable par l'app et le CLI.

## Contexte à lire

`reference/capture-format.md` ; ancien code `MameHelper.cs` (`-listfull`, lancement, conventions `roms/` et `sta/`).

## Spécification

1. `MameInstallation` : chemin, exécutable par OS (`mame.exe` sous Windows, sans tenir compte de la casse : chez l'utilisateur c'est `C:\MameNew\Mame.exe` ; `mame` ailleurs, et bundle `.app` éventuel sous macOS), version (`mame -version`), validation. Détection automatique des emplacements courants et de `PATH`. Par défaut `Mame.exe`. Le réglage permet de choisir un autre exécutable, car le dossier de l'utilisateur en contient plusieurs (`mameOkWithNeoGeo.exe` et des builds pour d'autres machines). L'app ne modifie jamais ces fichiers.
   - **Lire `mame.ini`** (et `ini/`) pour connaître `homepath`, `rompath` (liste séparée par `;`, chemins relatifs à `homepath`), `pluginspath`, `state_directory` et `snapshot_directory`, au lieu de supposer `roms/` comme l'ancien outil.
2. `GameCatalog` :
   - liste des jeux NeoGeo (filtrés par driver/BIOS `neogeo` via `-listxml`, ou `-listfull` + `-listclones`, au choix), avec titre, parent et présence de la ROM (zip ou dossier dans les `rompath` configurés) ;
   - **cache** du résultat sur disque, indexé par la version de MAME (`-listxml` est lent) ;
   - implémente `IGameRomLayoutProvider` (T04) à partir des entrées `<rom region= offset= size=>`.
3. `MameLauncher.Launch(game, options)` : `-pluginspath` vers le plugin livré, `-plugin nsworkshop`, `-window`, `-debug`, `-skip_gameinfo` ; variable `NEOSPRITES_EXCHANGE_DIR` ; suivi du processus (démarré, terminé, code de sortie) ; un seul MAME à la fois par projet.
4. `PluginChannel` :
   - envoi de commandes (écriture atomique de `command.json`) avec `Task` complétée à la réception du `status.json` correspondant (timeout) ;
   - `FileSystemWatcher` sur `captures/` → événement `CaptureArrived(path)`, robuste aux écritures partielles (attendre le renommage final) ;
   - état « plugin vivant » à partir de `status.json`.
5. `RomCacheService` : déclenche `dumpRoms` si le cache du jeu est absent ou périmé (version de MAME différente), avec progression.

## Critères d'acceptation

- [ ] Tests unitaires avec un **faux MAME** (petit exécutable ou script de test qui simule `-listxml`, `-version` et le plugin via le dossier d'échange).
- [ ] Test manuel avec l'utilisateur : lancement réel, capture déclenchée depuis l'app, dump ROM.
- [ ] Fonctionne avec des chemins contenant des espaces et des caractères non ASCII.

## Notes de passation

_(à remplir par l'agent)_
