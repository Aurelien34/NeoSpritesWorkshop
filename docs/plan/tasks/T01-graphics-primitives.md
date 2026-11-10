# T01 — Primitives graphiques (couleur, palette, pixels, PNG)

| Champ | Valeur |
|---|---|
| Statut | à faire |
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

- [ ] Tests : aller-retour `Raw → composantes → Raw` sur les 65 536 valeurs ; `FromLegacyRgb` reconstruit exactement les mots d'origine pour toutes les couleurs de `Examples/*.ngp`, hors palette par défaut (lire les fichiers dans le test, zlib + JSON, via `NSW_EXAMPLES_DIR` ; test `RequiresLegacyData`). Un test toujours exécuté couvre les 65 536 mots : `mot → RVB legacy (formule de lecture de l'ancien outil) → FromLegacyRgb → mot` identique.
- [ ] Tests : `ToArgb32` sur quelques valeurs de contrôle extraites de MAME (documenter la source dans le test).
- [ ] Un PNG écrit puis relu (par le `PngReader` de test et par un outil externe en vérification manuelle) est identique pixel pour pixel.
- [ ] Aucune allocation dans `Blit`/`BlitScaled` (vérifié par revue ou par un test avec `GC.GetAllocatedBytesForCurrentThread`).

## Notes de passation

_(à remplir par l'agent)_
