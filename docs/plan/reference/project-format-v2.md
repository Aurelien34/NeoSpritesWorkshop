# Format de projet v2 (`.ngp`)

Statut : **brouillon**, finalisé par T10. Toute modification doit être reportée ici.

## 1. Principes

- JSON UTF-8, indenté, **lisible et comparable dans Git**. Extension inchangée : `.ngp`.
- Compression optionnelle : si le fichier commence par `0x78` c'est du zlib. Le lecteur v2 accepte les deux formes ; l'écriture se fait en clair par défaut.
- Champ `version` obligatoire. Le lecteur refuse une version supérieure à celle qu'il connaît, avec un message clair.
- Les couleurs sont des **mots NeoGeo 16 bits bruts** écrits `"$7FFF"`.
- Les palettes sont dans une table et référencées par `id` (entier stable).
- Les champs inconnus sont conservés à la relecture si possible (compatibilité ascendante), sinon ignorés sans erreur.
- Au premier enregistrement d'un fichier v1, l'original est copié en `<nom>.ngp.v1.bak`.

## 2. Schéma

```jsonc
{
  "format": "neosprites-project",
  "version": 2,
  "game": "pulstar",                         // nom court MAME
  "palettes": [
    { "id": 0, "name": null, "colors": ["$0000", "$7FFF", "... 16 mots"] }
  ],
  "fixLayer": {
    "source": "game",                        // "game" (S-ROM) | "bios" (SFIX)
    "palettes": [0, 1, 2, "... 16 ids"],     // palettes matérielles 0–15
    "columns": 40,
    "rows": 32,                              // lignes matérielles 0–31
    "cells": [                               // une chaîne par ligne : 40 mots "pal<<12|tile" en hexa séparés par des espaces
      "00FF 00FF 00FF ...",
      "..."
    ]
  },
  "scenes": [
    {
      "id": "c5a1…",                         // GUID
      "name": "back_shmup",
      "autoAnimation": { "speed": 8, "enabled": true },
      "backdrop": "$8000",                   // couleur de fond, facultative
      "objects": [
        {
          "id": "9f2e…",
          "name": "win_0",                   // peut être null
          "x": 192,                          // convention SCB4 (0–511)
          "y": 16,                           // convention legacy : 496 − champ Y de SCB3
          "shrinkV": 255,
          "hidden": false, "locked": false,
          "source": { "capture": null, "sprite": 87 },  // facultatif : index du sprite matériel d'origine (ancien Scb1Address / 64), utilisé par l'export v1 et les outils qui trient par ordre matériel
          "columns": [
            {
              "shrinkH": 15,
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
    "prefix": null,                          // null = nom du fichier projet
    "spritePaletteBase": 16,
    "blocks": { "fixPalettes": true, "fixMap": true, "spritePalettes": true,
                "scb1": true, "scb2": true, "scb3": true, "scb4": true },
    "outputPath": null                       // chemin relatif au projet, facultatif
  },
  "editor": { }                              // état d'interface facultatif (zoom, scène active…), ignoré par le CLI
}
```

## 3. Invariants

- Toutes les colonnes d'un objet ont le même nombre de tuiles (hauteur de la chaîne). Le chargeur tolère l'écart (projets importés) mais l'éditeur le signale.
- 1 ≤ tuiles par colonne ≤ 32.
- Un objet = une chaîne sticky : colonne 0 = sprite principal, colonnes suivantes = sprites sticky.
- `palette` d'une tuile référence un `id` existant de `palettes`.
- L'ordre des objets dans `objects` = ordre d'émission (et donc de priorité d'affichage) à l'export.

## 4. Évolutions prévues (ne pas implémenter sans demande)

Calques/groupes, scènes animées (plusieurs frames), références à des captures sources, contraintes d'allocation VRAM (index de sprite de départ, palette de départ).
