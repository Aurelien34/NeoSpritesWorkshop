# NeoSprites Workshop

Outil multiplateforme (C# .NET 10 + Avalonia) pour capturer l'écran de jeux NeoGeo dans MAME, extraire des sprites, composer des scènes, éditer le fix layer et générer du code assembleur 68000 (vasm, syntaxe Motorola).

- **Plan et tâches** : `docs/plan/README.md` (lire en premier), fiches dans `docs/plan/tasks/`.
- **Références techniques** : `docs/plan/reference/` (la source MAME fait foi pour le matériel NeoGeo).
- **Hors Git** (absents des worktrees, à lire par chemin absolu) :
  - `C:\GitProjects\NeoSpritesWorkshop\NeoGeoExtract\` : l'**ancien** outil, en lecture seule, référence fonctionnelle uniquement ;
  - `C:\GitProjects\NeoSpritesWorkshop\Examples\` : projets `.ngp` legacy de l'utilisateur (dossier de travail) ; les tests utilisent leurs **copies versionnées** dans `tests/data/legacy/` (et `tests/data/legacy/NeoBubbleMan/` pour les assets de NeoBubbleMan : les tests ne lisent jamais un autre dépôt) ;
  - `C:\GitProjects\NeoSpritesWorkshop\Assets\` : captures d'écran de l'ancien outil.
- **MAME** : 0.276, `C:\MameNew\Mame.exe` (`NSW_MAME_DIR`), ROM dans `C:\MameNew\roms` (`NSW_ROMS_DIR`). Ce dossier sert aussi à d'autres projets : ne rien modifier dans `C:\MameNew` (exécutables, ini, plugins) sans l'accord de l'utilisateur.
- **Projet NeoGeo de référence** qui consomme les `.ngp` v1 et la sortie ASM (vasm) : `C:\GitProjects\NeoBubbleMan`, en lecture seule. Ne pas casser sa chaîne de build (README, décision D10).
- Ne jamais commiter de ROM, de dump de ROM, ni le contenu de `NeoGeoExtract/`, `Assets/` ou `Examples/`. Les `.ngp` d'exemple et leurs baselines ASM sont versionnés en copie dans `tests/data/` (décision de l'utilisateur, 2026-11-11).
- Code et commits en anglais ; build : `dotnet build src/NeoSpritesWorkshop.sln`, tests : `dotnet test src/NeoSpritesWorkshop.sln`.
- Avant de terminer une tâche : mettre à jour le statut et les notes de passation dans sa fiche.
