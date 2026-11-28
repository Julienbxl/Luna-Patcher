# Luna Patcher · édition TCL

Ce patcher Windows adapte le décodeur vidéo d’Amazon Luna pour Android TV à la résolution négociée avec le serveur. Sur une TCL 43A400Pro, Luna demandait au pilote Realtek de démarrer en 4K pour un flux H.264 en 1080p. Le correctif lui transmet la taille du flux et garde le mode basse latence activé.

## Utiliser le patcher

1. Extraire **LunaPatcher-TCL-Windows-x64.zip** dans un dossier et ouvrir **LunaPatcher.exe**. L’archive inclut Java, Apktool et l’outil de signature pour Windows 10/11 x64.
2. Cliquer sur **Parcourir…** et sélectionner son APK Amazon Luna pour téléviseur. Le nom d’origine peut contenir des espaces, des accents ou des parenthèses.
3. Laisser **Adapter le décodeur à la résolution négociée (TCL)** coché, cliquer sur **Créer l’APK signé…** et choisir le fichier de destination. Le patcher travaille sur une copie, signe le résultat et vérifie la signature.
4. Transférer l’APK signé sur la TV et l’installer avec la méthode de sideload habituelle. Avec un PC déjà autorisé en ADB, la commande est `adb -s ADRESSE_TV:5555 install -r "LunaPatched.apk"`.

Android exige le même certificat pour mettre une application à jour. La signature suit le comportement d’**Uber APK Signer**. Il utilise notamment la clé de développement Android du profil Windows si elle existe, puis sa clé de test intégrée en dernier recours. Conserver la même clé pour les mises à jour. En cas de conflit avec la signature Amazon, une désinstallation efface les données locales de Luna et nécessite une reconnexion. [Documentation Android](https://developer.android.com/studio/publish/app-signing)

## Compatibilité

| Fonction | Portée |
| --- | --- |
| Résolution négociée | Luna **1.14101.0018.0-release**, code **141001810**. Les empreintes des bibliothèques ARM 32 et 64 bits sont vérifiées avant modification. Une bibliothèque inconnue produit une erreur. |
| Basse latence seule | Décocher l’option TCL pour appliquer uniquement le filtre communautaire sur une version dont la méthode de sélection des codecs est reconnue. |
| Essai matériel | **TCL 43A400Pro**, Android TV 12, Realtek RTD2875P, ARM 32 bits. Le pilote a accepté 1920 × 1080 à 60 Hz en basse latence. Le flux a ensuite basculé en 720p et est revenu en 1080p. L’utilisateur a confirmé le fonctionnement en jeu. |

Le correctif se trouve dans `VideoPipeline::applyServerChannelConfig`, juste avant la création de `VideoDecoder` dans `libDCVClient.so`. Il utilise la largeur et la hauteur du flux lorsque toutes deux sont renseignées. Une taille absente conserve le comportement d’origine.

## Sources et compilation

Pour intégrer cette édition à un fork, copier les fichiers de **LunaPatcher-TCL-sources.zip** à la racine du dépôt et fusionner le README si nécessaire. Sous Windows x64 avec .NET Framework 4.8, la compilation s’exécute depuis PowerShell.

```powershell
.\build.ps1
```

Le script compile les sources C#, télécharge les versions épinglées des outils à la première compilation, vérifie leurs SHA-256 puis crée les deux ZIP dans `artifacts`. Le patcher distribué fonctionne hors ligne. Les deux archives sont construites à partir d’une liste explicite de fichiers.

La ligne de commande utilise le même traitement que l’interface. Choisir une destination libre. Dans PowerShell, le pipeline attend la fin de l’exécutable graphique.

```powershell
.\LunaPatcher.exe --patch ".\Amazon Luna (TV).apk" ".\LunaPatched.apk" | Out-Host
```

Ajouter `--latency-only` après le chemin de sortie pour le filtre seul. Le test ci-dessous utilise l’archive extraite et une copie personnelle de l’APK universel de la version indiquée.

```powershell
.\tests\smoke.ps1 -Patcher .\portable\LunaPatcher.exe -Apk ".\Amazon Luna (TV).apk"
```

## Origine

Cette édition communautaire contient une nouvelle interface et son code source. Le filtre de sélection des codecs reprend les travaux de mocelet, intégrés dans le patcher Windows de CloudGCouch. Le correctif de résolution a été testé sur TCL. [Patcher de CloudGCouch](https://github.com/CloudGCouch/Luna-Patcher) · [Travaux de mocelet](https://gist.github.com/mocelet/50d2f8ed391724b8f67a1478992fccea) · [Composants distribués](THIRD-PARTY.md)
