# T00 — Bootstrap du dépôt et de la solution

| Champ | Valeur |
|---|---|
| Statut | à faire |
| Dépend de | — |
| Débloque | T01, T20 (et indirectement tout) |
| Parallélisable avec | T02 |
| Taille | S |
| Fichiers possédés | `.gitignore`, `.gitattributes`, `.editorconfig`, `global.json`, `src/Directory.Build.props`, `src/Directory.Packages.props`, `src/NeoSpritesWorkshop.sln`, squelettes de `src/*/*.csproj` et `tests/*/*.csproj`, `.github/workflows/ci.yml` |

## Objectif

Mettre en place un dépôt Git propre et une solution .NET qui compile et passe les tests (vides) sur Windows, macOS et Linux. Les tâches suivantes doivent pouvoir ajouter leur code sans toucher à l'infrastructure.

## Contexte à lire

`docs/plan/README.md` (§3 architecture, §4 conventions).

## Travail

1. **Le dépôt Git existe déjà** (`https://github.com/Aurelien34/NeoSpritesWorkshop`, `main`, avec un `.gitignore` initial qui exclut déjà `NeoGeoExtract/`, `Assets/` et `Examples/`). Partir d'une branche `task/T00-bootstrap`. Vérifier avec `git status` qu'aucun de ces dossiers n'apparaît.
2. **Compléter** le `.gitignore` existant (.NET + Avalonia + JetBrains/VS + macOS ; attention, il exclut déjà `*.bin` : s'assurer que cela ne gêne pas les données de test, sinon ajouter des exceptions ciblées), qui exclut aussi `/NeoGeoExtract/`, `/Assets/`, `/Examples/`, `*.sta`, `*.zip`, `roms/`, `**/romcache/` et `tests/.local/` (données de test locales dérivées des fichiers de l'utilisateur). `.gitattributes` : fins de ligne normalisées ; `*.ngp`, `*.nscap` et `*.png` en binaire.
3. `global.json` qui épingle le SDK .NET 10 (dernière version de correctif disponible).
4. `src/Directory.Build.props` : `net10.0`, `Nullable=enable`, `ImplicitUsings=enable`, `TreatWarningsAsErrors=true`, `LangVersion=latest`, `Deterministic=true`, `InvariantGlobalization=true` sauf pour l'app si la localisation l'exige.
5. `src/Directory.Packages.props` (Central Package Management) avec les versions épinglées de : Avalonia (dernière stable, et la même version pour `Avalonia.Desktop`, `Avalonia.Themes.Fluent`, `Avalonia.Fonts.Inter`, `Avalonia.Headless.XUnit`), CommunityToolkit.Mvvm, AvaloniaEdit (version compatible avec Avalonia), xUnit, xunit.runner.visualstudio, Microsoft.NET.Test.Sdk, coverlet.collector.
6. Projets (vides mais compilables) : `NeoGeo.Core` (classlib, **aucune** référence de package), `NeoGeo.Mame` (classlib → Core), `NeoGeo.Cli` (console → Core, Mame ; `AssemblyName=neosprites`), `NeoSpritesWorkshop.App` (Avalonia → Core, Mame ; fenêtre vide « Hello »), `tests/NeoGeo.Core.Tests`, `tests/NeoGeo.Mame.Tests`, `tests/NeoSpritesWorkshop.App.Tests` (Avalonia.Headless). Un test trivial par projet de test.
7. Dossiers vides avec `.gitkeep` : `mame/plugins/neosprites/`, `tests/data/`.
8. `.github/workflows/ci.yml` : `dotnet build -c Release` puis `dotnet test` sur `windows-latest` et `ubuntu-latest` à chaque push et PR ; `macos-latest` seulement sur `main` et les tags (pour économiser les minutes, qui comptent 10 fois plus sur macOS pour un dépôt privé).
8bis. Dépôt GitHub déjà créé (README Q5). Avant chaque push, vérifier que rien de `NeoGeoExtract/`, `Assets/` ou `Examples/` n'est suivi. Proposer à l'utilisateur d'activer la protection de `main` (PR et CI verte obligatoires).
9. `.editorconfig` raisonnable (style C# standard, indentation de 4 espaces, `var` toléré).

## Critères d'acceptation

- [ ] `dotnet build src/NeoSpritesWorkshop.sln -c Release` et `dotnet test src/NeoSpritesWorkshop.sln` passent localement sans avertissement.
- [ ] `dotnet run --project src/NeoSpritesWorkshop.App` ouvre une fenêtre.
- [ ] `NeoGeo.Core.csproj` n'a aucune `PackageReference`.
- [ ] Aucun fichier binaire de build, ROM ou savestate n'est suivi par Git, ni rien de `NeoGeoExtract/`, `Assets/` ou `Examples/`.
- [ ] Une classe d'aide de test (`TestEnvironment`) expose `NSW_EXAMPLES_DIR`, `NSW_LEGACY_DIR`, `NSW_MAME_DIR` et `NSW_ROMS_DIR`, avec des attributs de saut (`[RequiresLegacyDataFact]`, `[RequiresRomsFact]` ou équivalent) utilisables par toutes les tâches.
- [ ] La section §3 du README est à jour si la structure a dû changer.

## Notes de passation

_(à remplir par l'agent)_
