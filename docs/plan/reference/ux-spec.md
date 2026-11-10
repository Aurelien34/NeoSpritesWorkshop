# Spécification UX

Objectif : un outil **ergonomique, intuitif et moderne**. Il s'inspire des éditeurs de niveaux et de pixel-art (Aseprite, Tiled, LDtk) plutôt que des formulaires WinForms actuels (cf. `Assets/*.png`).

## 1. Principes

- **Manipulation directe** sur le canvas : sélectionner, déplacer, zoomer à la souris et au clavier. Plus de boutons fléchés `< M > ^ v`.
- **Source et cible visibles en même temps** : on glisse des sprites d'une capture vers la scène. Fini la bascule « Active View » Project/Savestate.
- **Pixel-art net** : agrandissements entiers au plus proche voisin partout (canvas, vignettes, sélecteurs). Aucun lissage.
- **Annuler/rétablir** sur toute modification du projet.
- **Retour immédiat** : budgets (sprites /380, palettes /240) et aperçu toujours à jour, plus de bouton « Refresh counts ».
- Thèmes **sombre et clair** (sombre par défaut), interface localisable (anglais, français).
- Raccourcis clavier pour les actions fréquentes, affichés dans les infobulles et les menus.

## 2. Fenêtre principale

```
┌──────────────────────────────────────────────────────────────────────────────────────────┐
│ Menu · Barre d'outils : [Nouveau][Ouvrir][Enregistrer] | [▶ MAME][📷 Capturer] | [Annuler][Rétablir] | Jeu : Pulstar │
├───────────────┬──────────────────────────────────────────────────────┬───────────────────┤
│ EXPLORATEUR   │  Onglets : [Scène: back_shmup] [Capture: 20261110-…] │ INSPECTEUR        │
│ ▸ Scènes      │ ┌──────────────────────────────────────────────────┐ │ Objet : win_0     │
│   back_shmup  │ │                                                  │ │ X [192] Y [16]    │
│ ▸ Captures    │ │            CANVAS (zoom ×3, grille 16 px)        │ │ Zoom H ▬▬▬▬○ 15  │
│   ▣ 22:14:03  │ │      cadre 320×224, hors-écran grisé             │ │ Zoom V ▬▬▬▬○ 255 │
│   ▣ 22:15:40  │ │                                                  │ │ Colonnes : 2      │
│ ▸ Objets      │ └──────────────────────────────────────────────────┘ │ Palette : #3 ▦▦▦ │
│   (vignettes) │  Calques : ☑Fond ☑Sprites ☑Fix  ▶ Anim  🔍 300 %     │ Anim : 3 bits     │
├───────────────┴──────────────────────────────────────────────────────┴───────────────────┤
│ Panneau bas (onglets) : [Code généré] [Palettes] [Journal]   Budgets : 81/380 sprites · 23/240 palettes │
└──────────────────────────────────────────────────────────────────────────────────────────┘
```

Les panneaux sont redimensionnables, repliables, et leur disposition est mémorisée.

## 3. Parcours principaux

### P1 — Démarrer
1. Premier lancement : assistant qui demande le dossier MAME (détection automatique si possible), puis vérifie l'exécutable et la version.
2. Écran d'accueil : projets récents, « Nouveau projet », « Ouvrir ». Nouveau projet → choix du jeu dans la liste des jeux NeoGeo dont la ROM est présente, avec recherche et titres complets.

### P2 — Capturer
1. « ▶ MAME » lance le jeu avec le plugin (options : fenêtré, debug).
2. En jeu, l'utilisateur appuie sur le raccourci de capture du plugin, ou clique « 📷 Capturer » dans l'app.
3. La capture apparaît aussitôt dans l'explorateur, avec une vignette. Le premier passage déclenche le dump ROM avec une barre de progression.

### P3 — Extraire des sprites
1. Ouvrir une capture : onglet de canvas en lecture seule avec le rendu exact (zoom, animation).
2. Survol d'un pixel : l'objet et le sprite matériel sont surlignés, et une infobulle donne l'index, la tuile, la palette et le zoom.
3. Clic ou rectangle pour sélectionner ; Ctrl/Maj pour ajouter. La liste des objets de la capture est synchronisée avec la sélection.
4. Option « Fusionner les voisins » (ancien « Force sticky sprites ») pour regrouper les colonnes adjacentes en objets.
5. Pour ajouter à la scène : glisser vers l'onglet ou la liste de la scène, ou « Ajouter à la scène » (Ctrl+Entrée). Le fix layer et ses palettes se copient avec « Copier le fix layer ».

### P4 — Composer la scène
- Déplacement à la souris (magnétisme optionnel sur la grille de 8 ou 16 px) ou aux flèches (Maj = 8 px).
- Ordre d'affichage : glisser dans la liste, ou Ctrl+↑/↓ (avancer/reculer) et Ctrl+Maj+↑/↓ (premier/dernier plan).
- Renommer (F2), dupliquer (Ctrl+D), supprimer (Suppr), masquer, verrouiller.
- Inspecteur : position, zoom H et V avec aperçu en direct, palette, retournements, type d'animation.
- Lecture de l'auto-animation (▶) avec la vitesse de la scène, et avance image par image.
- Plusieurs scènes par projet.

### P5 — Fix layer
Éditeur dédié (onglet) :
- à gauche, sélecteur de tuiles de la S-ROM ou de la SFIX, zoomable, avec recherche par numéro, appliqué avec la palette choisie ;
- au centre, la grille 40×32 zoomable, avec les zones hors écran indiquées ;
- outils : crayon, rectangle, remplissage, pipette, texte (avec correspondance de caractères configurable et décalage) ;
- tuile de remplissage, et « remplir la ligne ».
Palettes du fix : édition dans l'éditeur de palettes.

### P6 — Palettes
Grille des palettes (fix 0–15 et palettes de la scène) avec le nombre d'utilisations.
- Le sélecteur de couleur travaille dans l'espace NeoGeo : 5 bits par composante plus le bit sombre, avec saisie hexadécimale `$xxxx` et aperçu RVB.
- Repérage des doublons et fusion.

### P7 — Exporter
Panneau « Code généré » :
- cases des blocs, préfixe, coloration syntaxique 68k ;
- copier, enregistrer sous, chemin d'export mémorisé dans le projet ;
- export auto à l'enregistrement (option).
Autres exports : image PNG de la scène ou d'un objet (×1 à ×4), et « Aperçu dans MAME » (injection, T15).

## 4. Raccourcis (indicatifs)

| Action | Raccourci |
|---|---|
| Zoom ± / 100 % / ajuster | Molette ou Ctrl+= / Ctrl+- · Ctrl+0 · Ctrl+9 |
| Déplacer la vue | Clic milieu ou Espace + glisser |
| Annuler / Rétablir | Ctrl+Z / Ctrl+Y (Cmd sur macOS) |
| Capturer | F9 dans l'app ; « * » (`KEYCODE_BACKSLASH`) dans MAME, car F9 y sert au frameskip |
| Lancer MAME | F5 |
| Grille | G |
| Lecture de l'animation | P |

## 5. Accessibilité et qualité

- Tout est navigable au clavier, avec des contrastes suffisants dans les deux thèmes.
- Aucun gel de l'interface : chargement des ROM, dump et rendu des vignettes se font en arrière-plan, avec une progression visible.
- Les erreurs (MAME introuvable, ROM manquante, capture illisible) sont expliquées en langage clair avec une action proposée.
