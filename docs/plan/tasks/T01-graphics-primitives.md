# T01 — Primitives graphiques (couleur, palette, pixels, PNG)

| Champ | Valeur |
|---|---|
| Statut | à valider |
| Dépend de | T00 |
| Débloque | T03, T05, T10, T21 |
| Parallélisable avec | T20, T02 |
| Taille | M |
| Fichiers possédés | `src/NeoGeo.Core/Graphics/**`, `tests/NeoGeo.Core.Tests/Graphics/**` |

## Objectif

Fournir les briques de base sans dépendance externe : couleur NeoGeo, palette, tampon de pixels ARGB32, opérations de dessin, encodeur PNG. Elles remplacent tout l'usage de Magick.NET.

## Contexte à lire

- `reference/neogeo-hardware.md` §7 (couleurs).
- `reference/legacy-ngp-format.md` §3 et §4.1 (conversion legacy).
- MAME `src/mame/neogeo/neogeo_v.cpp` : conversion couleur → RVB (`create_rgb_lookups` / résistances, bit sombre).

## Spécification

1. `NeoColor` (`readonly record struct`, mot brut `ushort Raw`) :
   - accès aux composantes 5 bits (`R5`, `G5`, `B5`) et au bit `Dark` ; construction depuis les composantes ;
   - `uint ToArgb32()` : **conversion identique à MAME** (tables précalculées pour les 65 536 valeurs, initialisation paresseuse et thread-safe) ;
   - `static NeoColor FromLegacyRgb(byte r, byte g, byte b, out bool ambiguous)` : formule de `legacy-ngp-format.md` §4.1, avec `ambiguous = true` si le vote majoritaire a été nécessaire ;
   - `ToString()` → `"$7FFF"` ; `Parse`/`TryParse` acceptant `$7FFF`, `0x7FFF` et `7FFF`.
2. `Palette` : 16 `NeoColor` immuables, égalité par valeur, `GetHashCode` efficace (pas de tuples imbriqués comme dans l'ancien code), `ReadOnlySpan<NeoColor>`. Une palette ARGB précalculée (`uint[16]`) est mise en cache pour le rendu.
3. `PixelBuffer` : `Width`, `Height`, `uint[] Pixels` (ARGB32 non prémultiplié, ligne par ligne), `Clear`, `Fill(rect)`, `Blit(src, x, y)` avec transparence binaire (alpha 0 ignoré), `BlitScaled(src, dstRect, entier)` au plus proche voisin, `Crop`, et accès `Span<uint> Row(int y)`.
4. `PngWriter.Write(Stream, PixelBuffer)` : PNG RGBA 8 bits, filtre 0 (ou Sub), compression `ZLibStream`, CRC32 maison (`Crc32` avec table, réutilisable ailleurs). Option : PNG indexé (PLTE + tRNS) pour l'export d'une tuile ou d'un objet à une palette.
5. `PngReader` minimal (RGBA/RGB 8 bits, non entrelacé) **uniquement pour les tests** (comparer avec les PNG de référence de MAME). Il peut aller dans le projet de test s'il ne sert pas ailleurs.

## Critères d'acceptation

- [x] Tests : aller-retour `Raw → composantes → Raw` sur les 65 536 valeurs ; `FromLegacyRgb` reconstruit exactement les mots d'origine pour toutes les couleurs de `Examples/*.ngp`, hors palette par défaut (lire les fichiers dans le test, zlib + JSON, via `NSW_EXAMPLES_DIR` ; test `RequiresLegacyData`). Un test toujours exécuté couvre les 65 536 mots : `mot → RVB legacy (formule de lecture de l'ancien outil) → FromLegacyRgb → mot` identique.
- [x] Tests : `ToArgb32` sur quelques valeurs de contrôle extraites de MAME (documenter la source dans le test).
- [x] Un PNG écrit puis relu (par le `PngReader` de test et par un outil externe en vérification manuelle) est identique pixel pour pixel.
- [x] Aucune allocation dans `Blit`/`BlitScaled` (vérifié par revue ou par un test avec `GC.GetAllocatedBytesForCurrentThread`).

## Notes de passation

**Fait** (branche `task/T01-graphics-primitives`), tout dans `src/NeoGeo.Core/Graphics/` (toujours aucune `PackageReference` dans `NeoGeo.Core`) et `tests/NeoGeo.Core.Tests/Graphics/`.

- `dotnet build src/NeoSpritesWorkshop.sln -c Release` : 0 avertissement. `dotnet test ... -c Release` : **74 tests réussis, 0 ignoré** (Core 71 dont 2 `RequiresLegacyData` exécutés, Mame 2, App 1). `dotnet format --verify-no-changes` propre sur les chemins possédés.
- PNG vérifié manuellement avec un décodeur externe (GDI+ `System.Drawing` sous Windows PowerShell) : identique pixel pour pixel.
- Détection d'encodage vérifiée à la main sur les 4 `Examples/*.ngp` et les 4 `.ngp` de `NeoBubbleMan/assets` : tous ScreenGeneo, cohérents ; les seules couleurs « ambiguës » (240 par fichier qui en contient) sont celles de la palette par défaut (fix).

**Formule MAME** (balise `mame0276`, `neogeo_v.cpp` `create_rgb_lookups`/`paletteram_w`, `resnet.cpp` `compute_resistor_weights`, `resnet.h` `combine_weights`) portée à l'identique, ordre des opérations flottantes compris (`NeoColorTables`, tables de 65 536 ARGB construites paresseusement via initialiseur de type, donc thread-safe). Les valeurs de contrôle des tests (`MameColorReference.cs`) ont été produites en compilant le code MAME lui-même (copié tel quel) avec g++ 64 bits. **Bit sombre : il assombrit** (tirage de 8200 Ω à la masse) ; ex. `$7FFF` → `#FFFFFF`, `$FFFF` → `#FBFBFB`. Le ⚠ de `reference/neogeo-hardware.md` §7 est levé et la section corrigée (petite modification de doc hors chemins possédés). Détail : le tirage combiné « sombre + shadow » est tronqué à 147 Ω (double passé à un paramètre `int` dans MAME), reproduit.

**API publique** (README §3 mis à jour) :
- `NeoColor(ushort Raw)` : `R5`, `G5`, `B5`, `Dark`, `FromComponents`, `ToArgb32()`, `ToArgb32Shadow()` (pens « shadow » de MAME, utile plus tard pour le rendu), `ComponentLevel(c5, dark, shadow)` (niveaux 8 bits, pour l'éditeur de palettes), `ToString()` → `$7FFF`, `Parse`/`TryParse` (`$7FFF`, `0x7FFF`, `7FFF`, 1 à 4 chiffres, espaces tolérés ; implémente `ISpanParsable`/`ISpanFormattable`).
- Legacy : `LegacyRgb(R, G, B)`, `enum LegacyColorEncoding { ScreenGeneo, Scaled }`, `FromLegacyRgb(r, g, b)` (ScreenGeneo, contrat initial), `FromLegacyRgb(r, g, b, out ambiguous)` (fiche), `FromLegacyRgb(r, g, b, encoding, out ambiguous)` et surcharge `LegacyRgb` ; `DetectLegacyEncoding(ReadOnlySpan<LegacyRgb>, out bool consistent)` ; `ToLegacyRgb()` (ScreenGeneo, sans perte, pour l'export v1 §5).
- `Palette` : 16 couleurs immuables (copiées), `Colors`/`RawColors` (`ReadOnlySpan`), indexeur, `Argb` (`ReadOnlySpan<uint>` précalculé en cache), `With(index, color)`, `Black`, égalité par valeur + `==`, hash calculé une fois (`HashCode.AddBytes`).
- `PixelRect` (X, Y, Width, Height ; `Intersect`, `Contains`, `FromEdges`).
- `PixelBuffer` : `Width`, `Height`, `Pixels`, `Bounds`, indexeur `[x, y]`, `Row(y)`, `Clear`, `Fill(rect)`, `Blit(src, x, y)` / `Blit(src, srcRect, x, y)`, `BlitScaled(src, x, y, scale)` / `BlitScaled(src, srcRect, x, y, scale)`, `Crop`, `Clone`. Écrêtage partout, transparence binaire (alpha 0 ignoré), aucune allocation (testé avec `GC.GetAllocatedBytesForCurrentThread`).
- `PngWriter.Write(Stream|string, PixelBuffer)` (RGBA 8 bits, filtre Sub, `ZLibStream`), `PngWriter.WriteIndexed(stream, w, h, indices, paletteArgb)` (8 bits indexé, PLTE + tRNS si une entrée n'est pas opaque).
- `Crc32.Compute` / `Crc32.Append` (convention zlib : `Append(Compute(a), b) == Compute(a+b)`).
- Test uniquement : `PngReader` (RGBA/RGB/indexé 8 bits, 5 filtres, vérifie les CRC) dans le projet de test.

**Écarts / choix**
- `ambiguous` (ScreenGeneo) est vrai si le vote majoritaire est nécessaire **ou** si les bits 1–0 d'une composante sont non nuls (triplet qui n'est pas une sortie de l'ancien outil, ex. palette par défaut 0/85/170/255). Pour `Scaled`, vrai si le triplet n'est pas exactement `c5 * 255 // 31`.
- Détection : on ignore les couleurs composées uniquement de 0/85/170/255 (palette par défaut) ; une seule autre couleur non conforme ScreenGeneo suffit à conclure `Scaled`. Limite connue : un fichier `vram_dump.lua` ne contenant que des composantes 0/255 (ou des niveaux multiples de 4 cohérents) serait vu comme ScreenGeneo ; improbable, à signaler en avertissement par T07 si besoin. `consistent = false` si des couleurs ne correspondent à aucune variante.
- `BlitScaled` prend une position + un facteur entier (et un `srcRect` optionnel) plutôt qu'un `dstRect` : le rectangle de destination est implicite (`srcRect.Size * scale`), l'écrêtage se fait sur le tampon.
- `Palette.Colors` est un `ReadOnlySpan<NeoColor>` (et non `NeoColor[]`) pour garantir l'immuabilité.
- `Palette.Argb` laisse l'index 0 opaque : la transparence de l'index 0 est l'affaire du moteur de rendu / de l'appelant (cf. test PNG indexé).
- `CoreInfo` (marqueur de T00) conservé.

**Points ouverts**
- Aucun bloquant. Si un jour MAME est compilé avec FMA/x87, les arrondis pourraient différer d'une unité sur un niveau ; les valeurs actuelles sont celles de MAME 64 bits standard (SSE2).
- T07 : utiliser `DetectLegacyEncoding` par fichier puis `FromLegacyRgb(..., encoding, out ambiguous)` et consigner variante + ambiguïtés dans les avertissements ; `ToLegacyRgb` pour l'export v1.
