# Étape 5 : revue initiale en vue d'ensemble (Initial Zoom Out Review)

**Cible :** `docs/designs/sharemydesktop.md` (lignes 1–1357, document entier)
**Contexte fourni aux relecteurs :** aucun fichier supplémentaire (le document ne contient aucun lien).
**Standard :** `zoom-out-standard` (zoom_out) ; aucun (inventive_catalyst, Mode REVIEW).

## Statut des relecteurs

| Relecteur | Angle | Statut |
| --- | --- | --- |
| `zoom_out` | Architecte sceptique : vue d'ensemble, réutilisation, altitude | completed |
| `inventive_catalyst` | Faux compromis (Mode REVIEW) | completed |

Bilan : 0 🔴 Blocker, 9 🟡 Major, 11 🟢 Nit (avant dédoublonnage entre étapes).

---

## Partie 1 : Zoom Out (architecte sceptique)

Verdict du relecteur : aucun Blocker. Le problème visé est le bon (plusieurs écrans visibles en même temps dans Teams, avec une sûreté par défaut) et le cœur est sobre. Les défauts portent sur l'altitude du plan détaillé, sur des optimisations figées avant mesure et sur des briques maison qui existent déjà.

### 🟡 ZO-M1. Le plan détaillé est au niveau du code (l. 703–1315)
* **Portée :** 66 entrées fichier par fichier, avec des signatures (l. 894–899, 973–977, 1009–1011), des seuils de détail (« au plus 2 essais » l. 896 ; 8192 px / 50 Mo l. 1038) et du boilerplate (`.editorconfig`, `global.json`, `Directory.Build.props`, l. 744–761).
* **Écart :** le contenu double le Technical Plan (machine à états, protocole, pipeline, journal décrits deux fois : l. 284–332 contre l. 986–1004, 1058–1100, 1125–1130), et ces doublons vont diverger. Les items 9 (créer ce document, l. 797) et 17 (« Delete après copie » de fichiers jamais créés, l. 873) sont des artefacts de plan.
* **Recommandation :** ne garder que les jalons et les composants avec leurs responsabilités et leurs interfaces. Les signatures, les seuils de détail et le boilerplate peuvent aller dans le suivi de tâches.

### 🟡 ZO-M2. Le pipeline GPU puis SIMD est figé avant la mesure du jalon 2 (l. 401–418, 478–486, 618–636, 1072–1078)
* **Écart :** le pipeline fixe une mise à l'échelle GPU, une relecture de 3,7 Mo et une conversion NV12 vectorisée, avec un chemin scalaire en parallèle, alors que le budget n'est fixé qu'après la mesure. L'alternative N est jugée coûteuse, mais le processeur vidéo D3D11 déjà utilisé sait sortir du NV12. La relecture passerait à 1,4 Mo et `Nv12Converter` disparaîtrait.
* **Recommandation :** faire du NV12 produit par le `VideoProcessor` le chemin de base, mesuré dès le jalon 2, avec un repli simple. N'ajouter le SIMD que si la mesure l'exige.

### 🟡 ZO-M3. Le build du filtre C++ dépend du build C# pour l'image neutre (l. 849–851, 941–947)
* **Écart :** `tools/NeutralFrameGen` (C#, qui référence `ShareMyDesktop.Core`) produit `neutral_nv12.bin` pendant le build du filtre. Le filtre dépend donc de `Nv12Converter` et du SDK .NET, alors que le texte dit qu'il ne connaît rien de l'application.
* **Recommandation :** versionner `neutral_nv12.bin` (fichier statique et petit), ou le régénérer seulement quand `neutral.png` change.

### 🟡 ZO-M4. Faire ou acheter : les alternatives A et B ne sont pas évaluées (l. 493–511, 184)
* **Écart :** ManyCam et XSplit sont « non évalués » et OBS préconfiguré est rejeté sans critère, alors que l'auteur est le seul support (l. 75) et que le responsable de maintenance n'est pas nommé (l. 184).
* **Recommandation :** chiffrer en deux lignes le coût des licences face au coût de maintenance. Dire précisément ce qu'un OBS portable préconfiguré ne couvre pas (scène neutre par défaut, raccourci d'arrêt, `--startvirtualcam`). Nommer le responsable avant l'approbation.

### 🟡 ZO-M5. Journal maison alors que `Microsoft.Extensions.Logging` est déjà adopté (l. 447–450, 1125–1130)
* **Écart :** un fournisseur de fichiers écrit à la main, avec rotation et file asynchrone, au motif « sans dépendance tierce », alors que le design accepte déjà Vortice.Windows et H.NotifyIcon.Wpf.
* **Recommandation :** utiliser un récepteur de fichiers existant (Serilog.Sinks.File, par exemple) branché sur `ILogger`.

### 🟢 Nits (Zoom Out)
* **ZO-N1. Version mineure du protocole superflue en v1 (l. 324–329, 686–689) :** le filtre et l'application sont livrés dans le même MSI ; une version majeure unique suffit jusqu'au premier besoin réel (Media Foundation).
* **ZO-N2. Contrat décrit quatre fois, et un export de test dans la DLL de production (l. 330–332, 779–786, 827–836, 922–926) :** faire de `smd_protocol.h` la seule référence et retirer `SmdGetLayoutInfo` de la DLL chargée dans Teams (tester les positions des champs avec un exécutable de test).
* **ZO-N3. Fonctions annexes spéculatives (l. 426–433, 1191–1224) :** l'aperçu à 5 i/s, `ScreenTipWindow`, `Strings.resx` pour une application uniquement en français, des réglages versionnés pour six champs.
* **ZO-N4. WPF et H.NotifyIcon pour une application sans fenêtre principale (l. 420–421, 637–645) :** la justification de l'alternative P est faible pour ce périmètre.
* **ZO-N5. `SessionWatcher` (l. 1100–1106) :** `SystemEvents.SessionSwitch` couvre déjà le verrouillage. Seul le bureau sécurisé (UAC) reste à écrire, et la fenêtre cachée peut être partagée avec `RegisterHotKey`.
* **ZO-N6. La règle « 0 lecteur → Neutral » est absente des Goals et des CUJ (l. 382–384, 1272) :** soit elle devient un but explicite, soit elle est retirée de la v1.
* **ZO-N7. Fraîcheur mal définie (l. 98–100 contre l. 315–318) :** G3 parle d'« image récente » alors que le contrat mesure un battement de boucle. Il faut l'écrire dans G3.
* **ZO-N8. Pari sur un format NV12 unique (l. 181–183, 339–341) :** en faire un critère d'arrêt explicite du jalon 1, avec un repli défini.

---

## Partie 2 : Inventive Catalyst (faux compromis)

Le relecteur a détecté des faux compromis : 4 Major, 4 Nit.

### 🟡 IC-1. Écran immobile et capture bloquée sont indiscernables (l. 91–94, 124–127, 412–415, 1090–1098)
* **Faux compromis :** « économie de CPU (G9) contre fraîcheur garantie (G3) ». Une capture qui cesse de livrer sans événement `Closed` (DWM redémarré, GPU bloqué) ressemble à un écran immobile. Le battement reste vivant, et la dernière image de l'écran est diffusée sans limite de durée. Le plan de vérification (l. 1343–1347) ne teste que des ruptures franches.
* **Résolution proposée :** un chien de garde de vivacité de la source, par exemple « le curseur bouge sur le moniteur capturé mais aucune image n'arrive depuis environ 1 s » → `Unavailable(CaptureFailed)`.
* **Coûts induits :** faux positifs à calibrer ; logique de santé supplémentaire à tester.

### 🟡 IC-2. L'arrêt d'urgence passe par la file d'événements et par le fil UI (l. 368–372, 436, 1003–1004, 1184–1189)
* **Faux compromis :** la sérialisation des événements et la cible de 200 ms sont traitées comme un seul bloc. `Stop` peut attendre derrière un `StartAsync` lent, et `RegisterHotKey` dépend du fil WPF.
* **Résolution proposée :** un coupe-circuit hors bande. Un indicateur atomique `ForceNeutral` est lu directement par `FramePipeline`, sur un fil dédié au raccourci. `Stop` est ensuite mis en file pour réconcilier l'état.
* **Coûts induits :** deux chemins à garder cohérents ; plus de cas de concurrence à tester.

### 🟡 IC-3. « Un moniteur entier suffit » face au risque principal de fuite de données (l. 66–70, 142–143, 589–596)
* **Faux compromis :** la capture d'une fenêtre est écartée pour son interface de sélection, alors que `GraphicsCapturePicker` fournit cette interface et qu'`IFrameSource` accepte déjà tout `GraphicsCaptureItem`.
* **Résolution proposée :** ajouter une entrée « Ma fenêtre… » avec le sélecteur natif, ou au moins l'inscrire dans Future Improvements.
* **Coûts induits :** nouvelles raisons pour `Unavailable` ; le sélecteur a besoin d'une fenêtre propriétaire.

### 🟡 IC-4. Incompatibilité de protocole : panne muette, et l'application ne la voit pas (l. 72–76, 324–329, 467–470)
* **Faux compromis :** un filtre ancien, resté chargé dans Teams après la mise à jour, sert l'image neutre et n'écrit pas la table des lecteurs. L'application voit 0 lecteur, repasse en `Neutral` et ne peut rien expliquer, ce qui contredit G7.
* **Résolution proposée :** un préfixe de négociation dont la disposition ne change jamais (`magic`, `protocolMajor`, statut du filtre), lisible par l'écran « État » (par exemple « Filtre obsolète : fermer Teams »).
* **Coûts induits :** un second contrat figé pour toujours.

### 🟢 Nits (Inventive Catalyst)
* **IC-5. Les 500 ms mêlent tolérance aux pauses du GC et détection d'un plantage (l. 98–100, 315–318, 833) :** le filtre pourrait attendre sur le handle du processus `writerProcessId` (avec contrôle de l'heure de création, contre la réutilisation de PID).
* **IC-6. La table des lecteurs est écrite dans l'objet qui contient les pixels de l'écran (l. 286–293, 319–323, 890–892) :** séparer un anneau en lecture seule d'un petit objet « présence ». L'alternative R écarte un second objet nommé pour un coût déjà accepté ici.
* **IC-7. Retour à `Neutral` à 0 lecteur (l. 382–384, 997) :** chaque coupure vidéo normale dans Teams oblige l'utilisateur à rechoisir son écran. Proposition : un état armé, sans capture, et une reprise par un geste explicite.
* **IC-8. Conversion NV12 sur le processeur, sauf mesure contraire (l. 478–486, 618–635) :** sonder au démarrage le support du NV12 par le processeur vidéo, et garder le chemin CPU en repli.
