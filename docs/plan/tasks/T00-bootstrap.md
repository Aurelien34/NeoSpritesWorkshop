# T00 — Bootstrap du dépôt et de la solution

| Champ | Valeur |
|---|---|
| Statut | à valider |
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

- [x] `dotnet build src/NeoSpritesWorkshop.sln -c Release` et `dotnet test src/NeoSpritesWorkshop.sln` passent localement sans avertissement.
- [x] `dotnet run --project src/NeoSpritesWorkshop.App` ouvre une fenêtre.
- [x] `NeoGeo.Core.csproj` n'a aucune `PackageReference`.
- [x] Aucun fichier binaire de build, ROM ou savestate n'est suivi par Git, ni rien de `NeoGeoExtract/`, `Assets/` ou `Examples/`.
- [x] Une classe d'aide de test (`TestEnvironment`) expose `NSW_EXAMPLES_DIR`, `NSW_LEGACY_DIR`, `NSW_MAME_DIR` et `NSW_ROMS_DIR`, avec des attributs de saut (`[RequiresLegacyDataFact]`, `[RequiresRomsFact]` ou équivalent) utilisables par toutes les tâches.
- [x] La section §3 du README est à jour si la structure a dû changer.

## Notes de passation

**Fait** (branche `task/T00-bootstrap`) : tous les livrables de la fiche.
- `global.json` (SDK 10.0.403, `rollForward: latestFeature`, pas de préversion), `.gitignore` complété, `.gitattributes`, `.editorconfig`, `src/Directory.Build.props`, `src/Directory.Packages.props` (CPM), `src/NeoSpritesWorkshop.sln`, 4 projets `src/` + 3 projets de test, `.github/workflows/ci.yml`, `mame/plugins/neosprites/.gitkeep`, `tests/data/.gitkeep`.
- `dotnet build src/NeoSpritesWorkshop.sln -c Release` : 0 avertissement, 0 erreur. `dotnet test ... -c Release` : 6 tests réussis (Core 3, Mame 2, App 1), 0 échec ; saut vérifié en vidant `NSW_MAME_DIR`.
- La fenêtre Avalonia n'a pas été ouverte à la main ; `MainWindow` est vérifiée par un test Avalonia.Headless.

**Versions épinglées** (vérifiées sur nuget.org) : Avalonia, Avalonia.Desktop, Avalonia.Themes.Fluent, Avalonia.Fonts.Inter, Avalonia.Headless.XUnit = **12.1.6** (stable, propriété `AvaloniaVersion`) ; Avalonia.AvaloniaEdit **12.0.0** (stable, ciblant Avalonia 12) ; CommunityToolkit.Mvvm **8.4.2** ; xunit.v3 **3.2.2** ; xunit.runner.visualstudio **3.1.5** ; Microsoft.NET.Test.Sdk **18.11.1** ; coverlet.collector **10.1.0**. AvaloniaEdit est déclaré dans `Directory.Packages.props` mais référencé par aucun projet (à ajouter par T27).

**Écarts / choix à connaître**
- **xUnit v3** au lieu de v2 : `Avalonia.Headless.XUnit` 12.x dépend de `xunit.v3.extensibility.core` ; mélanger v2 et v3 ne compile pas. Les attributs de test sont donc ceux de xunit v3 (`using Xunit;` implicite via `<Using Include="Xunit" />`).
- Avalonia **12** et non 11 (12.1.6 est la dernière stable, AvaloniaEdit 12.0.0 est compatible).
- `tests/` est hors de `src/` : ajout de `tests/Directory.Build.props` et `tests/Directory.Packages.props` qui importent ceux de `src/` (sinon Central Package Management et réglages communs ne s'appliqueraient pas).
- `TestEnvironment` est un fichier unique `tests/Shared/TestEnvironment.cs`, **lié** (`<Compile Include=... Link>`) dans chaque projet de test (namespace `NeoGeo.TestSupport`) ; pas de projet de test partagé. Tout nouveau projet de test doit ajouter ce lien. Propriétés : `ExamplesDir`, `LegacyDir`, `MameDir`, `RomsDir` (repli sur `<MameDir>oms`), `VasmPath`. Attributs : `[RequiresLegacyDataFact]` (NSW_EXAMPLES_DIR), `[RequiresLegacyToolFact]` (NSW_LEGACY_DIR), `[RequiresMameFact]`, `[RequiresRomsFact]`, `[RequiresVasmFact]`. Ils fixent seulement `Skip` ; les `Trait("Category", ...)` restent à poser par le test.
- `NeoGeo.Core` et `NeoGeo.Mame` contiennent chacun une classe marqueur minimale (`CoreInfo`, `MameInfo`) pour le test trivial ; à supprimer librement.
- `InvariantGlobalization=true` aussi pour l'App (pas de besoin de localisation ICU pour l'instant ; à revoir pour la traduction française, T20).
- `.gitignore` : les exceptions `!tests/data/**/*.bin|zip` permettent de versionner de petites données de test malgré `*.bin` et `*.zip`.
- La CI utilise `actions/checkout@v4` et `actions/setup-dotnet@v4` (versions non vérifiées en ligne) ; macOS seulement sur `main` et les tags via une matrice dynamique. Non exécutée (rien n'est poussé).

**Points ouverts / décisions pour l'utilisateur**
- Activer la protection de la branche `main` sur GitHub (PR obligatoire, checks `build-test (windows-latest)` et `build-test (ubuntu-latest)` requis). Non fait.
- Rien n'a été poussé ni fusionné.

