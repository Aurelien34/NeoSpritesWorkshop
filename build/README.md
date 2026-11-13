# Packaging

## Paquets locaux

`build/publish.ps1` produit un paquet autonome (aucun .NET à installer) pour un RID. Il fonctionne avec Windows PowerShell 5.1 et PowerShell 7 (`pwsh`, à installer sous Linux et macOS).

```powershell
./build/publish.ps1                                  # plateforme courante, version tirée de git describe (sinon 0.0.0-dev)
./build/publish.ps1 -Rid win-x64 -Version 1.0.0      # artifacts/NeoSpritesWorkshop-1.0.0-win-x64.zip
./build/publish.ps1 -Rid linux-x64 -NoArchive        # dossier seul, dans artifacts/staging/
```

RID pris en charge : `win-x64`, `win-arm64`, `osx-arm64`, `osx-x64`, `linux-x64`. Construire chaque paquet sur son OS : depuis Windows, les paquets macOS et Linux sont produits mais sans bits d'exécution (le script le signale). `artifacts/` est ignoré par Git.

| Plateforme | Archive | Contenu |
|---|---|---|
| Windows | `.zip` | `NeoSpritesWorkshop.exe`, `neosprites.exe`, `codegen.cmd`, `plugins/nsworkshop/`, `README.txt`, licence |
| macOS | `.zip` (`ditto`) | `NeoSpritesWorkshop.app` (`Contents/MacOS` : app, `neosprites`, `codegen` ; `Contents/Resources` : `.icns`, `plugins/nsworkshop/`), `README.txt`, licence |
| Linux | `.tar.gz` | `NeoSpritesWorkshop`, `neosprites`, `codegen`, `plugins/nsworkshop/`, `NeoSpritesWorkshop.desktop` + `install-desktop-entry.sh` + icône, `README.txt`, licence |

L'app trouve le plugin dans `plugins/` à côté de l'exécutable, puis dans `../Resources/plugins` (bundle macOS), puis dans `mame/plugins` d'un dossier parent (arbre de développement) : `MameLauncher.FindBundledPluginsDirectory`.

Choix de publication :

- **Autonome, ReadyToRun** : démarrage plus rapide, paquet plus gros (win-x64 : 126 Mo décompressé, 54 Mo zippé ; 108 Mo sans ReadyToRun). `-NoReadyToRun` pour un build plus rapide.
- **Pas de trimming** : l'app et le CLI sont publiés dans le même dossier et partagent le runtime, ce qui est impossible avec deux runtimes élagués différemment ; et le trimming de l'app produit 23 avertissements (IL2026, IL2067, IL2070, IL2072, IL2091 : `System.Text.Json` sans génération de source, injection de dépendances, localisation des vues par réflexion). Le gain serait faible (paquet élagué de l'app seule ≈ 147 Mo avec les symboles natifs).
- Les symboles natifs de SkiaSharp et HarfBuzzSharp (`*.pdb`, ≈ 100 Mo) sont retirés.

## Icône

Source : `src/NeoSpritesWorkshop.App/Packaging/icon-source.png` (PNG carré, pixel art, 8 bits non entrelacé). Déclinée par `dotnet run build/icon/GenerateIcon.cs [source.png] [dossier]` (application .NET en un fichier, plus proche voisin, sortie déterministe) dans `src/NeoSpritesWorkshop.App/Packaging/` : `icon.png` (256, fenêtre), `icon-512.png`, `icon.ico` (16–256, exécutable Windows), `icon.icns` (16–1024, macOS). Pour changer l'icône, remplacer `icon-source.png` et relancer le script.

## Release

Pousser un tag `v<x.y.z>` (ou `v<x.y.z>-<suffixe>` pour une pré-version) déclenche `.github/workflows/release.yml` : 4 jobs (`win-x64`, `linux-x64` sur Ubuntu, `osx-arm64` et `osx-x64` sur macOS) lancent `publish.ps1`, puis un job crée la release GitHub et y attache les archives. Les tests tournent sur le même tag dans `ci.yml`.

```sh
git tag v0.1.0 && git push origin v0.1.0
```

## Signature et notarisation macOS (non automatisées)

Sans signature, Gatekeeper bloque l'app téléchargée : clic droit > Ouvrir, ou `xattr -dr com.apple.quarantine NeoSpritesWorkshop.app` (indiqué dans `README.txt`). Pour signer, il faut un compte Apple Developer (certificat « Developer ID Application ») :

1. Produire le bundle sur un Mac : `./build/publish.ps1 -Rid osx-arm64 -Version 1.0.0 -NoArchive`.
2. Créer `entitlements.plist` avec `com.apple.security.cs.allow-jit`, `com.apple.security.cs.allow-unsigned-executable-memory` et `com.apple.security.cs.disable-library-validation` (nécessaires au runtime .NET), puis signer avec le runtime renforcé, fichiers internes d'abord :
   ```sh
   app=artifacts/staging/NeoSpritesWorkshop-1.0.0-osx-arm64/NeoSpritesWorkshop.app
   id="Developer ID Application: <Nom> (<TEAMID>)"
   find "$app/Contents/MacOS" -type f \( -name '*.dylib' -o -perm +111 \) -exec \
     codesign --force --timestamp --options runtime --entitlements entitlements.plist --sign "$id" {} \;
   codesign --force --timestamp --options runtime --entitlements entitlements.plist --sign "$id" "$app"
   codesign --verify --deep --strict "$app"
   ```
3. Notariser et agrafer :
   ```sh
   ditto -c -k --keepParent "$app" app.zip
   xcrun notarytool submit app.zip --apple-id <id> --team-id <TEAMID> --password <mot de passe d'app> --wait
   xcrun stapler staple "$app"
   ```
4. Re-zipper le dossier avec `ditto -c -k --sequesterRsrc --keepParent`.

Pour l'automatiser dans `release.yml` : importer le certificat (secret `.p12` en base64) dans un trousseau temporaire, ajouter les étapes 2–3 entre la publication `-NoArchive` et l'archivage, conditionnées à la présence des secrets pour rester non bloquantes.
