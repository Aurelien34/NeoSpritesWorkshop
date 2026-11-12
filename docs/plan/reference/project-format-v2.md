# Format de projet v2 (`.ngp`)

Statut : **v2 figé** (T10a). Implémentation : `src/NeoGeo.Core/Project/ProjectSerializer.cs`. Exemple de référence (synthétique) : `tests/data/v2/example.ngp`, comparé à la sortie du sérialiseur par les tests (`NSW_UPDATE_BASELINES=1` pour le régénérer après un changement **voulu**, à reporter ici).
Toute modification du schéma doit être reportée ici ; un changement incompatible impose `version: 3`.

## 1. Principes

- JSON UTF-8 sans BOM, **lisible et comparable dans Git**. Extension inchangée : `.ngp`.
- Mise en page stable (écrite par le sérialiseur) : indentation de 2 espaces, fins de ligne LF, saut de ligne final, ordre des propriétés fixe (celui du §2). Un objet ou un tableau ne contenant que des valeurs simples et tenant en 160 caractères est écrit sur **une ligne** (couleurs d'une palette, tuiles, `autoAnimation`, `source`, `blocks`…). Les caractères non ASCII des noms ne sont pas échappés.
- Compression optionnelle : si le fichier commence par `0x78` c'est du zlib. Le lecteur accepte les deux formes (et un BOM UTF-8 éventuel) ; l'écriture se fait toujours en clair.
- Le lecteur tolère les commentaires `//` et les virgules finales (fichiers édités à la main) ; il ne les réécrit pas.
- `format` et `version` obligatoires. `version` > 2 : refus avec un message clair (« écrit par une version plus récente… ») ; `version` < 2 : refus (le v1 n'a pas de champ `version`).
- Les couleurs sont des **mots NeoGeo 16 bits bruts** écrits `"$7FFF"` (4 chiffres hexadécimaux majuscules ; le lecteur accepte aussi `0x7FFF` et `7FFF`).
- Les palettes sont dans une table et référencées par `id` (entier ≥ 0, stable, unique).
- Champs inconnus : ceux du **niveau racine** sont conservés tels quels et réécrits (à la fin de l'objet racine) ; ceux des niveaux inférieurs sont ignorés sans erreur. `editor` est conservé tel quel.
- Écriture **atomique** (fichier temporaire dans le même dossier puis renommage).
- Enregistrement et format d'origine (README D10) : un document ouvert depuis un v1 est réenregistré **en v1** par défaut (exporteur legacy, T07). Avant la première réécriture du fichier v1 d'origine (en v1, ou lors d'une conversion en v2 au même chemin), il est copié en `<nom>.ngp.v1.bak` si cette copie n'existe pas déjà (elle n'est jamais écrasée).

## 2. Schéma

```jsonc
{
  "format": "neosprites-project",            // obligatoire, discriminant
  "version": 2,                              // obligatoire
  "game": "pulstar",                         // nom court MAME ("" si inconnu)
  "palettes": [
    { "id": 0, "name": null, "colors": ["$0000", "$7FFF", "... 16 mots exactement"] }
  ],
  "fixLayer": {
    "source": "game",                        // "game" (S-ROM) | "bios" (SFIX)
    "palettes": [0, 1, 2, "... 16 ids"],     // palettes matérielles 0–15 → id de la table
    "columns": 40,                           // doit valoir 40
    "rows": 32,                              // doit valoir 32 (lignes matérielles 0–31)
    "cells": [                               // 32 chaînes (ligne 0 en premier) : 40 mots "pal<<12|tile",
      "00FF 00FF 00FF ...",                  // 4 chiffres hexa majuscules séparés par un espace
      "..."
    ]
  },
  "scenes": [
    {
      "id": "c5a1e3f0-0000-4000-8000-000000000001",   // GUID ; régénéré s'il manque
      "name": "back_shmup",
      "autoAnimation": { "speed": 8, "enabled": true },
      "backdrop": "$8000",                   // couleur de fond, facultative (omise si absente)
      "objects": [
        {
          "id": "9f2e0000-0000-4000-8000-000000000002", // GUID ; régénéré s'il manque
          "name": "win_0",                   // peut être null (nom généré à l'export : index de l'objet)
          "x": 192,                          // convention SCB4 (0–511)
          "y": 16,                           // convention legacy : 496 − champ Y de SCB3 (peut être négatif)
          "shrinkV": 255,                    // 0–255
          "size": 8,                         // facultatif (D11) : hauteur matérielle, voir ci-dessous
          "hidden": false,                   // état d'édition (l'objet reste exporté)
          "locked": false,
          "source": { "sprite": 87 },        // facultatif (omis si absent) ; voir ci-dessous
          "columns": [
            {
              "shrinkH": 15,                 // 0–15
              "tiles": [
                { "tile": 44322, "palette": 3, "flipH": false, "flipV": false, "anim": "none" }  // anim : none | 2bit | 3bit
              ]
            }
          ]
        }
      ]
    }
  ],
  "export": {
    "prefix": null,                          // null = nom du fichier projet sans extension
    "spritePaletteBase": 16,                 // première palette matérielle des sprites
    "blocks": { "fixPalettes": true, "fixMap": true, "spritePalettes": true, "scb1": true, "scb2": true, "scb3": true, "scb4": true },
    "outputPath": null                       // chemin relatif au projet, facultatif
  },
  "editor": { }                              // facultatif (omis si absent), conservé tel quel, ignoré par le CLI
}
```

`size` (décision D11, T16) : **hauteur matérielle** de l'objet, c'est-à-dire le champ « taille » de SCB3 en tuiles (1–32), distincte du nombre de tuiles des colonnes. Avec un `shrinkV` < 255, le matériel lit des tuiles SCB1 au-delà de la taille (ex. taille 8, `shrinkV` 127 → tuiles 0–15) : les colonnes les portent (jusqu'à 32 tuiles) et `size` garde la taille. Absent = nombre de tuiles de la colonne 0 ; à l'export, chaque colonne écrit alors son propre nombre de tuiles dans SCB3 (comportement de l'ancien outil, sortie inchangée). Le sérialiseur n'écrit `size` que s'il diffère du nombre de tuiles de la colonne 0 : les fichiers existants ne changent pas. Quand `size` est présent, il est écrit dans SCB3 de toutes les colonnes, et toutes les tuiles des colonnes sont écrites dans SCB1. Tuiles lues par le matériel mais absentes de la colonne (`size` plus grand que le nombre de tuiles, ou zoom qui lit plus loin) : l'export n'écrit rien pour elles, le matériel affiche ce qui se trouve en VRAM (`VramBuilder` : mots nuls, donc tuile 0 palette 0) ; signalé par NSP017. Les tailles 33–63 (graphisme réduit répété) ne sont pas représentables.

`source` : `{ "capture": "…", "sprite": 87 }`, chaque membre facultatif (omis s'il est nul). `sprite` = index du sprite matériel d'origine (ancien `Scb1Address / 64`), utilisé par l'export v1 et les outils qui trient par ordre matériel. `capture` est réservé (référence libre à une capture source). Un lecteur doit traiter `source` absent, `null` ou sans `sprite` de la même façon.

Valeurs par défaut d'un membre absent à la lecture : `palettes`, `scenes`, `objects`, `columns`, `tiles` → liste vide ; `fixLayer` → 40 × 32 cellules `00FF`, 16 emplacements sur l'id 0, source `game` ; `autoAnimation` → `{ speed: 8, enabled: true }` ; `shrinkV` → 255 ; `size` → nombre de tuiles de la colonne 0 ; `shrinkH` → 15 ; `anim` → `none` ; `export` → valeurs ci-dessus ; `name` de scène → `"scene"`.

Erreurs de structure (refus de chargement, `ProjectFormatException` avec l'emplacement) : palette sans exactement 16 couleurs, couleur ou mot de cellule illisible, id de palette en double, `fixLayer` qui n'est pas 40 × 32 ou n'a pas 16 `palettes`, ligne de `cells` sans 40 mots, `anim` ou `fixLayer.source` inconnus, GUID invalide, `shrinkV`/`shrinkH` hors octet.

## 3. Invariants (vérifiés par `ProjectValidator`, pas au chargement)

Codes de diagnostic (`ProjectDiagnostic`) :

| Code | Gravité | Règle |
|---|---|---|
| NSP001 | erreur | id de palette en double |
| NSP002 | erreur | un emplacement de `fixLayer.palettes` référence un id inexistant |
| NSP003 | erreur | `palette` d'une tuile référence un id inexistant |
| NSP004 | erreur | objet sans colonne |
| NSP005 | erreur | colonne hors de 1–32 tuiles (une colonne peut avoir plus de tuiles que `size`) |
| NSP006 | avertissement | colonnes de nombres de tuiles différents (le matériel utilise la taille du sprite principal, `size` ou le nombre de tuiles de la colonne 0, pour toute la chaîne ; toléré pour les projets importés) |
| NSP007 | erreur | numéro de tuile > 20 bits |
| NSP008 | erreur | `shrinkH` > 15 |
| NSP009 | avertissement | `x` hors de 0–511 (9 bits exportés) |
| NSP010 | erreur | plus de 380 sprites matériels (somme des colonnes) dans une scène |
| NSP011 | erreur | plus de `256 − spritePaletteBase` palettes de sprites distinctes (par valeur) dans une scène (240 par défaut) |
| NSP012 | erreur | id de scène ou d'objet en double |
| NSP013 | avertissement | deux scènes de même nom |
| NSP014 | erreur | `spritePaletteBase` hors de 0–255 |
| NSP015 | avertissement | aucune scène |
| NSP016 | erreur | `size` hors de 1–32 |
| NSP017 | avertissement | `size` présent et le matériel lit (selon `size` et `shrinkV`, table de zoom standard) des tuiles au-delà de celles de la colonne : elles ne sont pas exportées (contenu de la VRAM affiché) |

Autres règles :
- Un objet = une chaîne sticky : colonne 0 = sprite principal, colonnes suivantes = sprites sticky.
- L'ordre des objets dans `objects` = ordre d'émission (et donc de priorité d'affichage) à l'export.
- L'ordre de `palettes` est significatif (ordre d'émission des palettes, cf. `legacy-ngp-format.md` §4.2) ; les doublons par valeur sont autorisés, mais l'éditeur n'en crée pas.

## 4. Évolutions prévues (ne pas implémenter sans demande)

Calques/groupes, scènes animées (plusieurs frames), références à des captures sources (`source.capture`), contraintes d'allocation VRAM (index de sprite de départ, palette de départ).
