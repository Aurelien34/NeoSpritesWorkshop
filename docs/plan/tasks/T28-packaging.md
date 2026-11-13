# T28 — Packaging multiplateforme et CI de release

| Champ | Valeur |
|---|---|
| Statut | en cours (branche task/T28-packaging) |
| Dépend de | T14, T20 (idéalement en fin de projet) |
| Débloque | diffusion |
| Parallélisable avec | T29 |
| Taille | M |
| Fichiers possédés | `build/**`, `.github/workflows/release.yml`, `src/NeoSpritesWorkshop.App/Packaging/**` (Info.plist, icônes, .desktop) |

## Objectif

Produire des livrables autonomes, sans .NET à installer, pour Windows, macOS et Linux, avec le plugin Lua inclus.

## Spécification

1. `dotnet publish` autonome pour `win-x64`, `win-arm64` (facultatif), `osx-arm64`, `osx-x64`, `linux-x64` ; essayer `PublishTrimmed` et `PublishReadyToRun` (désactiver le trimming en cas de problème avec Avalonia ou la réflexion, et documenter).
2. Contenu : application (exécutable `NeoSpritesWorkshop`, nom d'assembly fixé par T20), CLI `neosprites` (+ alias `codegen`), dossier `plugins/nsworkshop/`, licence, lisez-moi.
3. Formats :
   - Windows : zip (installeur facultatif, plus tard) ;
   - macOS : bundle `.app` (Info.plist, icône `.icns`) dans un `.zip` ou un `.dmg`, avec la procédure de signature et de notarisation documentée mais non bloquante ;
   - Linux : `tar.gz` avec un fichier `.desktop`, AppImage facultatif.
4. Icône de l'application (à concevoir simplement, ou fournie par l'utilisateur) déclinée aux formats requis.
5. Workflow `release.yml` déclenché par un tag `v*`, qui construit et attache les artefacts.
6. L'app localise son plugin à côté de l'exécutable, et dans le bundle sous macOS.

## Critères d'acceptation

- [ ] Les artefacts des 3 OS sont produits par la CI.
- [ ] Le lancement de l'artefact Windows est testé manuellement, et un autre OS si possible : l'app démarre, trouve le plugin et lance MAME.

## Notes de passation

_(à remplir par l'agent)_
