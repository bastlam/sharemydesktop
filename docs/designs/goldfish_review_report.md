Status: resolved

# Goldfish Annotated Review Report

**Résolution (2026-12-17) :** sur décision de l'auteur, les 22 PROPOSE FIX ont été appliquées à `sharemydesktop.md`, avec ses commentaires :
*   issue 6 : l'Alternative A est complétée par le motif donné par l'auteur (changer d'écran dans OBS est trop compliqué pour un utilisateur ordinaire) ; le coût des licences et le nom du responsable restent en Open Questions ;
*   issue 20 : conditions du test ajoutées (Teams 26304.1215.5447.8183, Windows 11 build 26300.10253, 2 écrans 1920×1080, 2 participants) ; le test ne couvrait que 2 flux, donc le document dit désormais « observé à 2 flux » et la vérification à 4 flux devient un critère du jalon 1 ;
*   issue 23 : la contestation est maintenue ; « capture de fenêtre prévue en version 2 » est ajouté à l'Alternative K et aux Future Improvements.

Écarts d'application par rapport aux corrections proposées :
*   issue 5 : le jalon de chaque fichier figure dans un tableau « Fichiers par jalon », et non dans une ligne par item ;
*   les tests ont été répartis en items 65 à 65d, et quatre items ont été ajoutés (67 à 70) ;
*   la valeur de cadence de l'issue 17 a été corrigée (416 667 unités de 100 ns).

**Target:** `docs/designs/sharemydesktop.md` (`full file`, l. 1–1357)
**Source des constats :** [consolidated_review_report.md](consolidated_review_report.md) (actions A1 à A26), avec les détails des rapports d'étape.

Bilan du classement sur 27 constats : 22 PROPOSE FIX (dont l'issue 13 avec une partie contestée et l'issue 26 avec une partie déclinée), 2 ESCALATE, 1 CONTEST, 2 DECLINE. A19 est scindé en deux (issues 19 et 20).

## Prioritized Findings & AI Suggestions

### [Issue 1] [`design_critic`, `inventive_catalyst`, `comprehension`, `implementation_readiness`, `style`] - Severity: Blocker (A1)
*   **Affected Scope:** [Lines 91-104](sharemydesktop.md#L91-L104) (G3), [266-270](sharemydesktop.md#L266-L270), [302-318](sharemydesktop.md#L302-L318), [373-418](sharemydesktop.md#L373-L418), [1090-1106](sharemydesktop.md#L1090-L1106)
*   **Discrepancy Description:** Garantir l'absence d'image figée. Windows.Graphics.Capture ne livre rien si l'écran ne change pas, et la boucle republie alors la dernière image. Une capture bloquée (bureau sécurisé de l'UAC, DWM, GPU) ressemble donc à un écran immobile : le battement reste frais et le filtre ne passe jamais à l'image neutre. Le mécanisme qui détecte l'UAC n'est pas nommé.
*   **Rationale:** Ajouter un chien de garde de la vivacité de la source, indépendant du battement de la boucle. Pour chaque rupture (UAC, verrouillage, moniteur perdu, DWM, GPU, veille), donner le signal système exact et son test. Définir « image récente » une fois pour toutes.
*   ***AI Suggestion:*** PROPOSE FIX
*   ***Justification:*** Le constat est exact. Le battement prouve que l'application tourne, pas que la capture vit. La garantie centrale de G3 repose donc sur des signaux que le document ne nomme pas. Il n'existe pas de signal parfait : un écran vraiment immobile et une capture bloquée sans aucun signal ne se distinguent pas. Le correctif nomme chaque signal et ajoute une heuristique fondée sur le pointeur. Le risque restant (capture bloquée sans signal ni mouvement du pointeur : la dernière image, déjà diffusée légitimement, continue) est inscrit dans la section des risques (issue 11).
*   ***Proposed Edit:***
    *   Location : Plan technique, nouvelle sous-section « Détection des ruptures » après « L'application C# ». Mise à jour de G3 et du point « Pipeline ».
    *   Change : ajouter une définition et un tableau.
        *   **Définitions.** *Image récente (filtre)* : `writerHeartbeatQpc` a moins de 500 ms. *Source vivante (application)* : en état `Screen`, une image Windows.Graphics.Capture a été reçue depuis le dernier mouvement du pointeur sur le moniteur capturé, ou il y a moins de 1 s.
        *   **Tableau signal → événement → test :**

            | Rupture | Signal | Événement | Test d'acceptation |
            | --- | --- | --- | --- |
            | Verrouillage | `WTS_SESSION_LOCK` / `UNLOCK` (`WTSRegisterSessionNotification`) | `SessionLocked` / `SessionUnlocked` | Win+L pendant la diffusion |
            | Déconnexion de la console | `WTS_CONSOLE_DISCONNECT`, `WTS_REMOTE_CONNECT` | `SessionLocked` | changement d'utilisateur rapide |
            | Invite UAC | `EVENT_SYSTEM_DESKTOPSWITCH` (`SetWinEventHook`), puis `OpenInputDesktop` et `GetUserObjectInformation(UOI_NAME)` : nom ≠ « Default », ou échec d'ouverture | `SecureDesktopEntered` / `Left` | lancer un programme en administrateur |
            | Moniteur perdu ou résolution changée | `GraphicsCaptureItem.Closed` ; `WM_DISPLAYCHANGE` suivi d'une vérification que le moniteur existe toujours | `SourceFailed(MonitorLost)` | Win+P « Second écran uniquement » ; débrancher le câble |
            | DWM ou GPU | `DXGI_ERROR_DEVICE_REMOVED` / `RESET` sur un appel D3D ; exception du pool d'images | `SourceFailed(GpuDeviceLost)` | désactiver puis réactiver la carte graphique dans le Gestionnaire de périphériques |
            | Veille | `WM_POWERBROADCAST` : `PBT_APMSUSPEND` / `PBT_APMRESUMEAUTOMATIC` | `Suspended` / `Resumed` | mise en veille pendant la diffusion |
            | Capture bloquée sans signal | le pointeur a bougé sur le moniteur capturé et aucune image n'est arrivée depuis 1 s | `SourceStalled` → `Unavailable(CaptureStalled)` | test simulé dans `FramePipelineTests` (horloge et source factices) |

        *   **G3, phrase ajoutée :** « La vivacité de la capture est surveillée indépendamment de la boucle (voir Détection des ruptures). »

### [Issue 2] [`codebase_details`] - Severity: Blocker (A3)
*   **Affected Scope:** [Lines 294-297](sharemydesktop.md#L294-L297), [890-893](sharemydesktop.md#L890-L893), [970-972](sharemydesktop.md#L970-L972)
*   **Discrepancy Description:** Cycle de vie de la mémoire partagée. Le filtre garde l'objet ouvert tant que Teams lit la caméra. Si l'application est relancée, `MemoryMappedFile.CreateNew` échoue (l'objet existe encore), et le document traite ce cas comme une « instance fantôme ».
*   **Rationale:** Ouvrir l'objet existant ou le créer. Le filtre détecte le changement d'écrivain et rouvre l'objet. Tester le cas « application relancée pendant que Teams lit ».
*   ***AI Suggestion:*** PROPOSE FIX
*   ***Justification:*** C'est un vrai défaut de fonctionnement. Le nom est versionné (`.v1`) et la taille est fixe pour une version majeure, donc on peut rouvrir l'objet sans risque.
*   ***Proposed Edit:***
    *   Location : Contrat, point « Créateur » (l. 294-297) ; item 28 `FrameRingWriter` ; item 19 `FrameRingReader` ; tests 63 et 66.
    *   Change :
        *   « Créateur » devient : « L'application ouvre l'objet s'il existe, sinon le crée (`MemoryMappedFile.CreateOrOpen`, taille fixe `SMD_TOTAL_SIZE`). Si l'objet existe, elle vérifie `magic`, `protocolMajor` et la taille. Elle réinitialise ensuite l'en-tête dans cet ordre : `writerHeartbeatQpc = 0`, puis tous les seqlocks remis à zéro, puis `latestSequence = 0`, puis `writerGeneration += 1` et le nouveau `writerProcessId`. Le premier battement n'est écrit qu'après la première image publiée. L'instance unique reste garantie par le mutex `Local\ShareMyDesktop.App`, pas par la création de l'objet. »
        *   Filtre : « Si `writerGeneration` change, le filtre abandonne son image en cours et relit `latestSequence`. Si l'en-tête est incohérent, il ferme et rouvre l'objet au plus une fois par seconde. »
        *   Tests : « application relancée pendant qu'un lecteur est connecté » en C# et en C++.

### [Issue 3] [`zoom_out`, `comprehension`, `design_critic`, `implementation_readiness`] - Severity: Blocker (A4)
*   **Affected Scope:** [Lines 284-332](sharemydesktop.md#L284-L332), [780-786](sharemydesktop.md#L780-L786), [827-836](sharemydesktop.md#L827-L836), [960-977](sharemydesktop.md#L960-L977)
*   **Discrepancy Description:** Figer le contrat binaire : table champ / type / position / taille, valeurs numériques, alignements, algorithme déterministe de choix du tampon, barrières mémoire.
*   **Rationale:** Une seule source de vérité.
*   ***AI Suggestion:*** PROPOSE FIX
*   ***Justification:*** Les champs sont listés, mais leurs positions ne le sont pas. Un filtre et une application écrits séparément ne seraient pas compatibles. La table doit figurer dans le document de conception, puisque `smd_protocol.h` n'existe pas encore. Cet en-tête devra la reproduire, et `docs/protocol.md` la reprendra.
*   ***Proposed Edit:***
    *   Location : remplacer les points « En-tête », « Écriture », « Lecture » et « Lecteurs » de la section Contrat (l. 298-323) par une table et deux algorithmes.
    *   Change :
        *   Entiers en little-endian, champs alignés sur leur taille, en-tête réservé de 4 096 octets. Taille totale `SMD_TOTAL_SIZE` = 4 096 + 3 × 1 382 400 = 4 151 296 octets.

            | Position | Taille | Champ | Valeur ou rôle |
            | --- | --- | --- | --- |
            | 0 | 4 | `magic` | 0x31444D53 (« SMD1 ») |
            | 4 | 2 | `protocolMajor` | 1 |
            | 6 | 2 | `protocolMinor` | 0 |
            | 8 | 4 | `headerSize` | 4096 |
            | 12 | 4 | `totalSize` | 4 151 296 |
            | 16 | 4 | `width` | 1280 |
            | 20 | 4 | `height` | 720 |
            | 24 | 4 | `pixelFormat` | 0x3231564E (FourCC « NV12 ») |
            | 28 | 4 | `stride` | 1280 (Y et UV) |
            | 32 | 4 | `frameSize` | 1 382 400 |
            | 36 | 4 | `frameRateNumerator` | 24 |
            | 40 | 4 | `frameRateDenominator` | 1 |
            | 44 | 4 | `writerProcessId` | PID de l'application |
            | 48 | 4 | `writerGeneration` | +1 à chaque démarrage de l'application |
            | 52 | 4 | réservé | 0 |
            | 56 | 8 | `writerHeartbeatQpc` | QPC du dernier tour de boucle, 0 = aucun |
            | 64 | 8 | `qpcFrequency` | `QueryPerformanceFrequency` |
            | 72 | 8 | `latestSequence` | 0 = aucune image ; n ≥ 1 sinon |
            | 80 | 48 | réservé | 0 |
            | 128 + 64·k | 64 | `slot[k]`, k = 0..2 | +0 `seqlock` (u64), +8 `sequence` (u64), +16 `timestampQpc` (i64), +24 `contentKind` (u32), le reste réservé |
            | 512 + 64·r | 64 | `reader[r]`, r = 0..15 | +0 `processId` (u32), +4 `instanceId` (u32), +8 `lastReadQpc` (i64), +16 `filterProtocolMajor` (u16), +18 `filterProtocolMinor` (u16), +20 `status` (u32 : 0 OK, 1 version incompatible, 2 en-tête invalide), +24 `filterVersion` (u32), le reste réservé |
            | 1536 | 2 560 | réservé | 0 |
            | 4096 + 1 382 400·k | 1 382 400 | `frame[k]` | Y 1280×720, puis UV entrelacé 1280×360 |

        *   `contentKind` : 0 Neutre, 1 Écran, 2 Caméra, 3 Image, 4 Indisponible.
        *   **Écriture** (un seul fil écrivain) : la séquence suivante est n = `latestSequence` + 1, dans le tampon k = n mod 3, qui n'est jamais le dernier publié. Étapes : `seqlock[k]` += 1 (impair, `Interlocked.Increment`) ; écriture des pixels ; `sequence`, `timestampQpc`, `contentKind` ; `seqlock[k]` += 1 (pair, `Interlocked.Increment`, barrière complète) ; `Interlocked.Exchange(latestSequence, n)`.
        *   **Lecture** : n = lecture acquise de `latestSequence`. Si n = 0, image neutre. Sinon k = n mod 3 ; s1 = `seqlock[k]` (acquise) ; si s1 est impair, nouvel essai ; copie ; barrière de lecture ; s2 = `seqlock[k]`. La copie est valide si s1 = s2 et `sequence[k]` = n. Au plus 2 essais ; sinon le filtre renvoie la dernière copie valide qu'il garde en mémoire, à condition qu'elle respecte la règle des 500 ms, sinon l'image neutre.
        *   `smd_protocol.h` reproduit cette table avec des `static_assert` ; `docs/protocol.md` la recopie.

### [Issue 4] [`comprehension`, `design_critic`, `implementation_readiness`] - Severity: Blocker (A5)
*   **Affected Scope:** [Lines 368-387](sharemydesktop.md#L368-L387), [986-1004](sharemydesktop.md#L986-L1004)
*   **Discrepancy Description:** Écrire la table état × événement (état, événement, état suivant, source, image servie), y compris les sorties de `Unavailable` et la règle des lecteurs.
*   **Rationale:** Sinon l'implémenteur décide lui-même des transitions.
*   ***AI Suggestion:*** PROPOSE FIX
*   ***Justification:*** Les sorties de `Unavailable` (moniteur perdu, GPU, webcam) ne sont pas définies. Le correctif dépend de la décision sur la règle des lecteurs (issue 7, variante proposée : garder la règle).
*   ***Proposed Edit:***
    *   Location : Plan technique, point « Machine à états » : remplacer la liste à puces par la table ci-dessous. Item 30 : « la table du document fait foi ».
    *   Change :

        | État courant | Événement | État suivant | Source active | Image publiée |
        | --- | --- | --- | --- | --- |
        | tout état | `Stop` | `Neutral` | aucune | neutre (publiée avant l'arrêt de la source) |
        | tout état sauf `Unavailable(session)` | `SessionLocked`, `SecureDesktopEntered`, `Suspended` | `Unavailable(SessionLocked / SecureDesktop / Suspended)` | aucune | neutre |
        | `Unavailable(session)` | `SessionUnlocked`, `SecureDesktopLeft`, `Resumed` | `Neutral` | aucune | neutre |
        | `Unavailable(session)` | `Select*` | inchangé (ignoré, noté dans le journal) | aucune | neutre |
        | `Neutral`, `Camera`, `Image`, `Unavailable(autre)` | `SelectScreen(m)` | `Screen(m, démarrage)` | ancienne source arrêtée, puis écran m | neutre jusqu'à la première image |
        | `Screen(m, démarrage)` | `SourceStarted` (première image reçue) | `Screen(m, diffusion)` | écran m | écran |
        | `Screen(*)` | `SelectScreen(m')` | `Screen(m', démarrage)` | écran m' | neutre jusqu'à la première image |
        | tout état | `SelectCamera` | `Camera(démarrage)`, puis `Camera` à la première image | webcam | neutre jusqu'à la première image |
        | tout état | `SelectImage(f)` | `Image(f)`, ou `Neutral` avec message si le fichier est illisible | aucune | image choisie |
        | `Screen(*)` | `SourceFailed(MonitorLost)` | `Unavailable(MonitorLost)` | aucune | neutre |
        | `Screen(*)` | `SourceStalled` | `Unavailable(CaptureStalled)` | aucune | indisponible |
        | `Screen(*)`, `Camera` | `SourceFailed(GpuDeviceLost)` | `Unavailable(GpuDeviceLost)` | aucune | indisponible |
        | `Camera` | `SourceFailed(CameraLost / CameraBusy / CameraAccessDenied)` | `Unavailable(raison)` | aucune | indisponible |
        | `Screen(m, diffusion)` | `ReadersLost` (voir issue 7) | `Neutral` | aucune | neutre |
        | `Unavailable(autre)` | aucun retour automatique | sortie seulement par `Select*` ou `Stop` | — | inchangée |
        | autre combinaison | — | inchangé, noté dans le journal | — | — |

        Dans les lignes « tout état », `Unavailable(session)` est exclu pour les événements `Select*`. `IsScreenBroadcasting` n'est vrai qu'en `Screen(m, diffusion)`.

### [Issue 5] [`zoom_out`, `implementation_readiness`, `codebase_details`] - Severity: Blocker (A6)
*   **Affected Scope:** [Lines 709-761](sharemydesktop.md#L709-L761), [849-851](sharemydesktop.md#L849-L851), [941-958](sharemydesktop.md#L941-L958), [1238-1324](sharemydesktop.md#L1238-L1324)
*   **Discrepancy Description:** Rendre le plan exécutable :
    *   rattacher chaque fichier à un jalon ;
    *   corriger les dépendances : l'image neutre est nécessaire au jalon 1, alors que `Nv12Converter` n'arrive qu'au jalon 2, et le journal du filtre n'arrive qu'au jalon 5 ;
    *   fournir un script d'enregistrement du filtre pour le développement ;
    *   compléter la chaîne de build : restauration, ordre de construction, BaseClasses en bibliothèque statique, garde CA1416, couverture ;
    *   fixer les versions des paquets et décrire les interops WinRT, D3D et WIC.
*   **Rationale:** Selon le standard, l'implémenteur ne doit avoir aucune décision à prendre.
*   ***AI Suggestion:*** PROPOSE FIX
*   ***Justification:*** Chaque défaut relevé est exact (`msbuild` sans `-restore`, `/WX` sur les BaseClasses, CA1416 ne reconnaît pas `ApiInformation` comme garde, `dotnet format` échoue sur une solution qui contient un vcxproj). Une limite : les numéros de version des paquets ne peuvent pas être connus aujourd'hui sans accès au dépôt NuGet. Le correctif fixe la règle (versions épinglées au jalon 1 dans `Directory.Packages.props`) plutôt que des numéros inventés.
*   ***Proposed Edit:***
    *   Location : « Ordre de réalisation » ; items 1, 2, 14, 15, 25, 26, 61, 66 ; Verification Plan ; nouveaux items.
    *   Change :
        *   **Jalons.** Ajouter une ligne `Jalon : n` à chaque item. Jalon 1 : 1–7, 10, 13–24, 26–29, 39, 58, 63, 64, 66, `tools/dev/*`. Jalon 2 : 32, 36–38, 41. Jalon 3 : 30, 31, 33–35, 40, 42–44, 62. Jalon 4 : 11, 12, 48–57. Jalon 5 : 45–47, 65. Jalon 6 : 8, 9, 59, 60. `Nv12Converter` et `CameraLog` passent au jalon 1.
        *   **Image neutre.** Voir l'issue 14 : `neutral_nv12.bin` est versionné dans le dépôt, donc le jalon 1 ne dépend plus d'un outil construit.
        *   **Nouveaux items** `tools/dev/register-filter.ps1` et `unregister-filter.ps1` : ils demandent l'élévation et lancent `regsvr32` sur la DLL Debug ou Release.
        *   **BaseClasses.** Nouveau projet `src/ShareMyDesktop.Camera.BaseClasses/` (bibliothèque statique, `/W3`, sans `/WX` ni `/analyze`).
        *   **Bibliothèque commune du filtre.** Nouveau projet `src/ShareMyDesktop.Camera.Core/` (bibliothèque statique) qui contient `FrameRingReader`, `NeutralFrame` et `CameraLog`. La DLL et `ShareMyDesktop.Camera.Tests` s'y lient tous les deux.
        *   **Build.** `msbuild ShareMyDesktop.sln -restore -p:Configuration=Release -p:Platform=x64` construit d'abord les projets C++, puis C#. Le projet de tests C# dépend du vcxproj du filtre (`ProjectReference` avec `ReferenceOutputAssembly=false`) et copie la DLL. `dotnet format` vise chaque csproj, pas la solution.
        *   **CA1416.** Gardes `OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041)` autour de `IsCursorCaptureEnabled`.
        *   **Couverture.** Paquet `coverlet.collector` ; `dotnet test --collect:"XPlat Code Coverage"` ; le seuil est vérifié par `reportgenerator`.
        *   **Paquets.** Gestion centralisée dans un nouveau fichier `Directory.Packages.props` : Vortice.Direct3D11, Vortice.DXGI, H.NotifyIcon.Wpf, Serilog.Extensions.Logging.File (issue 20), xunit, xunit.runner.visualstudio, Microsoft.NET.Test.Sdk, coverlet.collector, et pour le C++ le paquet NuGet Microsoft.googletest.v140.windesktop.msvcstl.static.rt-static. Les versions stables sont épinglées au jalon 1 et ne changent que par une modification de ce fichier.
        *   **Interop**, ajouté à l'item 32 :
            *   `IGraphicsCaptureItemInterop` est obtenu par `GraphicsCaptureItem.As<IGraphicsCaptureItemInterop>()` (CsWinRT) ;
            *   l'`IDirect3DDevice` WinRT vient de `CreateDirect3D11DeviceFromDXGIDevice` (P/Invoke `d3d11.dll`) ;
            *   la texture d'une image capturée s'obtient par `IDirect3DDxgiInterfaceAccess.GetInterface` sur `frame.Surface`.
        *   **Décodage d'image** (items 34 et 40) : `Windows.Graphics.Imaging.BitmapDecoder` (WinRT, pas d'interop WIC directe), sortie `Bgra8`.

### [Issue 6] [`zoom_out`, `design_critic`, `structural`] - Severity: Blocker (A2)
*   **Affected Scope:** [Lines 49-56](sharemydesktop.md#L49-L56), [184-185](sharemydesktop.md#L184-L185), [493-511](sharemydesktop.md#L493-L511)
*   **Discrepancy Description:** Justifier le choix de construire plutôt qu'adopter :
    *   dire ce qu'un OBS portable préconfiguré (scène neutre, `--startvirtualcam`, raccourci) ne couvre pas ;
    *   chiffrer les licences de ManyCam ou XSplit face au coût de maintenance ;
    *   nommer le responsable de maintenance et le critère d'arrêt ;
    *   remplacer le préfixe « Rejected by author ».
*   **Rationale:** Le standard demande des raisons de rejet concrètes.
<!-- Compliqué pour un utilisateur lambda de modifier obs pour capturer un autre écran par exemple. -->
*   ***AI Suggestion:*** ESCALATE
*   ***Justification:*** Le rejet d'OBS et des licences est une décision de l'auteur, prise pendant l'idéation et confirmée de vive voix pendant la rédaction (OBS fonctionne, mais il est trop compliqué pour les collègues ; licences non évaluées). Les éléments qui manquent ne figurent dans aucun fichier que le relecteur pouvait lire et ne peuvent venir que de vous :
    *   ce qui a été essayé avec OBS, et ce qui a échoué ;
    *   le prix d'une licence et le nombre de postes ;
    *   le nom du responsable de maintenance.

    Un point du constat est en revanche contestable : le préfixe « Rejected by author: » est le format imposé par le modèle de document EGM (`references/design_doc.md`), qui exige déjà une justification technique après le préfixe.
*   ***Proposed Edit:***
    *   Location : Alternatives A et B ; Open Questions (responsable de maintenance).
    *   Change : aucune modification sans vos informations. Si vous les donnez :
        *   l'Alternative A recevra la liste de ce qu'OBS préconfiguré ne couvre pas (image neutre imposée au niveau du filtre quand l'application est arrêtée, repli au verrouillage et à l'UAC, export de diagnostic, installation pour tout le poste sans configuration par utilisateur), à valider par vous ;
        *   l'Alternative B recevra le coût des licences ;
        *   l'Open Question recevra un nom et le critère d'arrêt.

### [Issue 7] [`zoom_out`, `inventive_catalyst`, `comprehension`, `design_critic`, `implementation_readiness`] - Severity: Major (A7)
*   **Affected Scope:** [Lines 112-115](sharemydesktop.md#L112-L115), [319-323](sharemydesktop.md#L319-L323), [382-384](sharemydesktop.md#L382-L384), [897-899](sharemydesktop.md#L897-L899), [1272](sharemydesktop.md#L1272)
*   **Discrepancy Description:** Trancher la règle des lecteurs. Soit la retirer de la v1 (le compteur devient un simple diagnostic). Soit en faire un objectif explicite, en définissant le cas « 0 lecteur au moment du choix », la pause de la vidéo dans Teams, le débordement des 16 cases et la clé PID + instance.
*   **Rationale:** Les cinq étapes de la revue l'ont relevée.
*   ***AI Suggestion:*** PROPOSE FIX
*   ***Justification:*** La règle vient du brief (« plus aucune application qui lit la caméra » fait partie des ruptures). Le correctif la garde et la définit, sans changer cette décision. Si vous préférez la retirer, dites-le pendant la résolution.
*   ***Proposed Edit:***
    *   Location : G3 (nouveau cas) ; Contrat « Lecteurs » ; table état × événement ; CUJ 3.
    *   Change :
        *   Un lecteur est identifié par la paire (`processId`, `instanceId`), où `instanceId` est un compteur propre à chaque processus. Il est actif si `lastReadQpc` a moins de 2 s.
        *   L'événement `ReadersLost` est émis en état `Screen(m, diffusion)` quand on passe d'au moins 1 lecteur actif à 0 pendant **5 s de suite**. Ce délai couvre Teams qui rouvre la caméra ou met la vidéo en pause.
        *   Choisir l'écran sans aucun lecteur est permis : la règle ne joue qu'après qu'au moins un lecteur a été vu.
        *   Table pleine (16 cases) : le filtre lit sans case et écrit l'événement dans son journal. L'application affiche « nombre de lecteurs inconnu » et n'émet jamais `ReadersLost` tant qu'une case est refusée (`readerOverflow` est écrit dans l'en-tête à la position 80).
        *   G3 reçoit le cas suivant : « plus aucune application ne lit la caméra pendant 5 s : image neutre ».

### [Issue 8] [`inventive_catalyst`, `design_critic`, `implementation_readiness`] - Severity: Major (A8)
*   **Affected Scope:** [Lines 95-97](sharemydesktop.md#L95-L97), [202-206](sharemydesktop.md#L202-L206), [436-438](sharemydesktop.md#L436-L438), [1000-1011](sharemydesktop.md#L1000-L1011)
*   **Discrepancy Description:** Arrêt d'urgence hors bande : le raccourci est traité sur un fil dédié, l'image neutre est publiée avant l'arrêt de la source, la « dernière image » est invalidée, et le pire cas est mesuré. Reformuler la promesse : les images déjà envoyées restent visibles chez les autres pendant la latence de Teams.
*   **Rationale:** Un `Stop` mis en file derrière d'autres événements, ou une boucle qui publie une image d'écran juste après, contredit CUJ 2.
*   ***AI Suggestion:*** PROPOSE FIX
*   ***Justification:*** Le constat est exact. La promesse « l'image suivante envoyée à Teams est l'image neutre » ne tient compte ni de la latence réseau ni des images déjà encodées.
*   ***Proposed Edit:***
    *   Location : G3 (premier cas), CUJ 2, « Raccourci global », items 28, 30, 41, 52.
    *   Change :
        *   Le raccourci est reçu par une fenêtre de messages sur un fil dédié, qui n'est pas celui de l'interface.
        *   `Stop` contourne la file d'événements. Sous le verrou de l'écrivain, il passe l'état à `Neutral`, met à zéro la « dernière image convertie » et publie l'image neutre. Il demande ensuite l'arrêt de la source.
        *   La boucle ne publie une image de source qu'en tenant le même verrou et après avoir vérifié l'état. Aucune image d'écran ne peut donc suivre un `Stop`.
        *   CUJ 2, « Then » : « l'image publiée suivante est l'image neutre (cible : moins de 200 ms après l'appui, mesurée dans le journal) ; les autres participants peuvent encore voir l'écran pendant la latence de Teams, de l'ordre d'une seconde ».

### [Issue 9] [`inventive_catalyst`, `comprehension`, `design_critic`, `implementation_readiness`] - Severity: Major (A9)
*   **Affected Scope:** [Lines 286-329](sharemydesktop.md#L286-L329), [681-683](sharemydesktop.md#L681-L683), [890-899](sharemydesktop.md#L890-L899)
*   **Discrepancy Description:** Sécurité et robustesse de la section partagée :
    *   DACL et niveau d'intégrité explicites ;
    *   lecture possible sans écriture dans la table ;
    *   validation de la taille et de l'en-tête dans le filtre ;
    *   nombre d'essais seqlock borné ;
    *   critère go/no-go du jalon 1 pour Teams, Edge et Chrome.
*   **Rationale:** L'accès depuis Chrome, Edge et WebView2 n'est supposé que par analogie avec OBS.
*   ***AI Suggestion:*** PROPOSE FIX
*   ***Justification:*** Le constat est exact : la « sécurité par défaut du créateur » n'est pas spécifiée, et un hôte sandboxé peut ne pas ouvrir l'objet du tout.
*   ***Proposed Edit:***
    *   Location : Contrat « Nom » ; item 19 ; item 28 ; jalon 1.
    *   Change :
        *   **Création.** L'objet est créé avec un descripteur explicite (SDDL `D:P(A;;GA;;;<SID de l'utilisateur>)(A;;GA;;;SY)`), avec le niveau d'intégrité moyen par défaut.
        *   **Filtre, ouverture.** Il essaie `FILE_MAP_READ | FILE_MAP_WRITE`, puis `FILE_MAP_READ` seul. En lecture seule, il ne réserve pas de case de lecteur et l'écrit dans son journal.
        *   **Filtre, validation.** Avant toute lecture, `VirtualQuery` doit indiquer une taille ≥ `SMD_TOTAL_SIZE`, et l'en-tête doit être valide.
        *   **Seqlock.** Au plus 2 essais (déjà prévu à l'issue 3).
        *   **Go/no-go du jalon 1.** La mire est visible dans le nouveau Teams, Edge et Chrome sous les deux systèmes, et le journal du filtre de chaque hôte indique « ring opened read-write ». Si un hôte refuse l'accès, on applique le plan B de l'issue 10.

### [Issue 10] [`zoom_out`, `design_critic`, `implementation_readiness`] - Severity: Major (A10)
*   **Affected Scope:** [Lines 163-183](sharemydesktop.md#L163-L183), [339-352](sharemydesktop.md#L339-L352), [598-616](sharemydesktop.md#L598-L616), [711-716](sharemydesktop.md#L711-L716)
*   **Discrepancy Description:** Plans B du jalon 1 : refus du NV12 (second type de média), accès refusé à la section, journal du filtre non inscriptible dans un hôte sandboxé, Softcam non conforme. Ajouter aux Open Questions l'hypothèse « Softcam éprouvé avec Teams ».
*   **Rationale:** Le jalon 1 est le plus risqué, et le document ne dit pas quoi faire s'il échoue.
*   ***AI Suggestion:*** PROPOSE FIX
*   ***Justification:*** Le constat est exact. J'avais écrit « filtre déjà éprouvé avec Teams » (Alternative M) sans aucune preuve dans le document.
*   ***Proposed Edit:***
    *   Location : Jalon 1 ; Open Questions ; Alternative M.
    *   Change : tableau « Échec au jalon 1 → plan B » :

        | Échec au jalon 1 | Plan B |
        | --- | --- |
        | NV12 refusé par un hôte | le filtre propose en plus YUY2 1280×720, converti dans le filtre (second type, après NV12) |
        | Accès refusé à la section | niveau d'intégrité bas (SDDL `S:(ML;;NW;;;LW)`) après revue de sécurité ; sinon l'hôte concerné sort de la matrice |
        | Journal non inscriptible | le journal se désactive sans erreur (déjà prévu) ; l'état du filtre reste visible par `status` dans la table des lecteurs |
        | Softcam non conforme avec Teams | écriture directe à partir des BaseClasses (Alternative M) |

        *   Open Question ajoutée : « Softcam fonctionne avec le nouveau Teams : non vérifié, à confirmer au jalon 1 ».
        *   Alternative M : « déjà éprouvé avec Teams » devient « utilisé avec Teams selon son projet, non vérifié ».

### [Issue 11] [`design_critic`, `structural`] - Severity: Major (A11)
*   **Affected Scope:** document entier (risques dispersés l. 66-76, 155-185, 673-689)
*   **Discrepancy Description:** Le standard exige une section « Risks & Mitigations ». Elle doit couvrir :
    *   la dérive de DirectShow ;
    *   les hôtes durcis ;
    *   les EDR ;
    *   les fuites hors du flux (notifications toast, HDR) ;
    *   le mainteneur unique ;
    *   les limites (nombre de flux, 16 lecteurs, 4K) ;
    *   un nouveau test à chaque version de Teams et des navigateurs.
*   **Rationale:** Plusieurs risques ne sont traités nulle part.
*   ***AI Suggestion:*** PROPOSE FIX
*   ***Justification:*** Le constat est exact : le standard l'exige et la section n'existe pas.
*   ***Proposed Edit:***
    *   Location : nouvelle section H2 « Risks & Mitigations » après « Non-Functional Requirements ».
    *   Change : tableau (risque, probabilité, impact, mitigation, critère d'arrêt) :
        *   Teams ou Chromium abandonnent DirectShow → composant Media Foundation (Future Improvements) ; arrêt si aucun hôte de la matrice ne voit la caméra.
        *   Hôte durci ou EDR qui bloque la DLL → signature, accord de l'informatique, plan B de l'issue 10.
        *   Notifications toast ou fenêtres pop-up sur l'écran diffusé → elles sont diffusées : conseil dans le guide (mode Concentration de Windows), risque accepté.
        *   Contenu HDR ou protégé (DRM) → rendu noir ou délavé, risque accepté et documenté.
        *   Capture bloquée sans signal ni mouvement du pointeur → la dernière image légitime continue, risque résiduel de l'issue 1, accepté.
        *   Mainteneur unique → protocole et conception documentés ; critère d'arrêt (Open Question).
        *   Limites : 4 flux testés, 16 lecteurs, sources jusqu'en 4K.
        *   Nouveau test de la matrice (Teams, Edge, Chrome) à chaque version majeure.

### [Issue 12] [`comprehension`, `design_critic`, `implementation_readiness`, `style`] - Severity: Major (A12)
*   **Affected Scope:** [Lines 124-127](sharemydesktop.md#L124-L127), [478-486](sharemydesktop.md#L478-L486), [717-720](sharemydesktop.md#L717-L720), [1337-1350](sharemydesktop.md#L1337-L1350)
*   **Discrepancy Description:** G9 et les critères des jalons doivent être chiffrés : un budget provisoire « à confirmer », une métrique et une règle de décision au jalon 2, et une méthode de mesure des délais (200 ms, 500 ms, 1 s) et de la lisibilité.
*   **Rationale:** Un objectif sans chiffre ne se vérifie pas.
*   ***AI Suggestion:*** PROPOSE FIX
*   ***Justification:*** Le constat est exact. Les valeurs ci-dessous sont **des propositions de ma part**, à valider ou corriger par vous.
*   ***Proposed Edit:***
    *   Location : G9 ; Budget de ressources ; Jalon 2 ; Verification Plan.
    *   Change :
        *   **Budget provisoire.** ShareMyDesktop utilise au plus 10 % du processeur total et 20 % du moteur GPU 3D ou vidéo (Gestionnaire des tâches, moyenne sur 60 s), avec un écran 4K animé à 24 i/s sur le portable le plus modeste.
        *   **Règle de décision au jalon 2.** Si le budget est dépassé, on passe à 20 i/s puis on mesure à nouveau. S'il l'est encore, on passe à la conversion NV12 sur le GPU, puis on mesure à nouveau. S'il l'est toujours, on arrête et on révise la conception.
        *   **Mesure des délais.**
            *   200 ms : écart entre l'appui sur le raccourci et la publication neutre, tous deux horodatés en QPC dans le journal.
            *   500 ms : écart entre l'arrêt de la console et la première image neutre servie, d'après le journal du filtre.
            *   1 s (CUJ 1) : écart entre le clic et la première image d'écran publiée, d'après le journal.
        *   **Lisibilité.** Réunion à 4 flux ; pour 10 situations, un observateur dit à quelle étape d'un exercice se trouve chaque participant. Critère : au moins 9 bonnes réponses sur 10.

### [Issue 13] [`zoom_out`, `inventive_catalyst`, `implementation_readiness`] - Severity: Major (A13)
*   **Affected Scope:** [Lines 401-418](sharemydesktop.md#L401-L418), [618-636](sharemydesktop.md#L618-L636), [1009-1078](sharemydesktop.md#L1009-L1078)
*   **Discrepancy Description:** Le constat porte sur deux points :
    *   évaluer au jalon 2 le NV12 produit par le `VideoProcessor` comme chemin de base mesuré, et n'ajouter le SIMD que si besoin ;
    *   préciser la propriété des textures Windows.Graphics.Capture, le modèle de fils de D3D11, `RowPitch`, le choix de l'adaptateur, l'échec du processeur vidéo et le chemin de `ImageSource`.
*   **Rationale:** Moins de code, et des points d'implémentation à ne pas laisser ouverts.
*   ***AI Suggestion:*** PROPOSE FIX (sur les précisions ; la partie « NV12 GPU comme base » est contestée)
*   ***Justification:*** Le choix « mise à l'échelle sur le GPU, conversion sur le processeur » est une décision de l'auteur, consignée avec son motif dans l'Alternative N. Le NV12 GPU y est déjà le levier de repli mesuré au jalon 2. Je ne propose donc pas d'en changer. Les précisions techniques demandées sont en revanche justes.
*   ***Proposed Edit:***
    *   Location : Pipeline ; items 32, 36, 38, 39.
    *   Change :
        *   **Texture capturée.** Elle est copiée (`CopyResource`) dans une texture propre au pipeline dans le gestionnaire `FrameArrived`, puis l'image Windows.Graphics.Capture est libérée tout de suite.
        *   **Fils et D3D11.** Un seul fil, celui de la boucle, utilise le contexte immédiat. Le gestionnaire `FrameArrived` n'utilise que la copie, protégée par `ID3D10Multithread::SetMultithreadProtected(true)`.
        *   **`RowPitch`.** La conversion lit ligne par ligne avec le `RowPitch` de `Map`, jamais avec 1280 × 4.
        *   **Adaptateur.** C'est celui qui affiche le moniteur capturé (`IDXGIOutput` correspondant au `HMONITOR`), sinon l'adaptateur par défaut.
        *   **Processeur vidéo absent** (format refusé par `CheckVideoProcessorFormat`) : rendu d'un quadrilatère avec un échantillonneur linéaire sur une chaîne de mipmaps, puis noté dans le journal.
        *   **`ImageSource`.** Décodage par `BitmapDecoder`, mise à l'échelle par `BitmapTransform` (processeur), puis `Nv12Converter`. Le GPU n'est pas utilisé.

### [Issue 14] [`zoom_out`, `design_critic`, `implementation_readiness`, `style`] - Severity: Major (A14)
*   **Affected Scope:** [Lines 849-851](sharemydesktop.md#L849-L851), [901-907](sharemydesktop.md#L901-L907), [941-947](sharemydesktop.md#L941-L947)
*   **Discrepancy Description:** Découpler le build du filtre de .NET : versionner `neutral_nv12.bin` (ou ne le régénérer que si le PNG change), et vérifier par un test qu'il est égal à l'image neutre de l'application.
*   **Rationale:** Le build C++ dépend aujourd'hui d'un outil C# construit avant lui.
*   ***AI Suggestion:*** PROPOSE FIX
*   ***Justification:*** Le constat est exact, et il corrige aussi l'ordre des jalons (issue 5).
*   ***Proposed Edit:***
    *   Location : items 14, 20, 25 ; tests.
    *   Change :
        *   `neutral_nv12.bin` est versionné dans `assets/`.
        *   `NeutralFrameGen` est lancé à la main quand `neutral.png` change.
        *   Le vcxproj n'appelle plus aucun outil.
        *   Un test C# (`StaticFramesTests`) vérifie que la conversion de `neutral.png` est égale, octet par octet, au fichier `.bin`.

### [Issue 15] [`implementation_readiness`] - Severity: Major (A15)
*   **Affected Scope:** [Lines 1132-1141](sharemydesktop.md#L1132-L1141), [1191-1204](sharemydesktop.md#L1191-L1204)
*   **Discrepancy Description:** La lecture C# de l'anneau, nécessaire à l'aperçu, à l'écran « État » et au diagnostic, n'est pas décrite : `FrameRingInspector`, conversion NV12 → BGRA, période d'interrogation.
*   **Rationale:** Aucun fichier ne porte cette lecture.
*   ***AI Suggestion:*** PROPOSE FIX
*   ***Justification:*** Le constat est exact.
*   ***Proposed Edit:***
    *   Location : nouvel item `src/ShareMyDesktop.Core/Protocol/FrameRingInspector.cs` (jalon 4).
    *   Change :
        *   Le composant fournit une vue en lecture seule de la même projection en mémoire, avec la même règle seqlock que le filtre.
        *   `TryCopyLatest(Span<byte>)` sert à l'aperçu, interrogé 5 fois par seconde. La conversion NV12 → BGRA se fait à demi-résolution (640×360) sur le processeur.
        *   `ReadStatus()` lit les lecteurs, leur `status` et l'en-tête, pour l'écran « État » (interrogé une fois par seconde) et pour le diagnostic.

### [Issue 16] [`comprehension`, `design_critic`, `implementation_readiness`] - Severity: Major (A16)
*   **Affected Scope:** [Lines 23-28](sharemydesktop.md#L23-L28), [82](sharemydesktop.md#L82), [101-104](sharemydesktop.md#L101-L104), [173-176](sharemydesktop.md#L173-L176), [208-216](sharemydesktop.md#L208-L216), [349](sharemydesktop.md#L349), [373-379](sharemydesktop.md#L373-L379), [459-476](sharemydesktop.md#L459-L476), [731](sharemydesktop.md#L731), [797](sharemydesktop.md#L797), [913](sharemydesktop.md#L913), [1252-1255](sharemydesktop.md#L1252-L1255)
*   **Discrepancy Description:** Le document se contredit à plusieurs endroits :
    *   ce que `Unavailable` fait publier (neutre ou indisponible), et ce qu'en dit l'Overview ;
    *   CUJ 3 annonce que « application arrêtée » s'affiche dans l'application, ce qui est impossible si elle a planté ;
    *   Windows 10 est promis à partir de 1903 mais testé seulement en 22H2 ;
    *   G4 repose sur la seule bordure ;
    *   chemins d'installation et `regsvr32` ;
    *   noms des journaux du filtre ;
    *   l'item 9 et la mention « dépôt vide ».
*   **Rationale:** Un lecteur ne sait pas quelle version croire.
*   ***AI Suggestion:*** PROPOSE FIX
*   ***Justification:*** Chaque point est exact. Plusieurs viennent de la résolution de la contradiction 4 pendant la rédaction, appliquée partiellement.
*   ***Proposed Edit:***
    *   **Overview** (l. 22-24) : « Par défaut, et dès qu'un problème survient, la webcam diffuse l'image neutre (ou, pour une panne technique, une image « source indisponible »). »
    *   **CUJ 3** : scindé en 3a (plantage : le filtre sert l'image neutre, et la raison n'est visible nulle part ailleurs que dans le journal du filtre) et 3b (moniteur perdu, verrouillage : image neutre, et la raison est affichée dans l'application).
    *   **Windows 10** : « s'installe à partir de 1903 ; testé et pris en charge sur 22H2 ; 1903 à 21H2 au mieux », dans l'Overview, G1 et les Non-Goals.
    *   **G4** : la bordure est un rappel, pas la garantie. L'indicateur qui fait foi est l'icône de notification, et la bordure peut ne pas se voir en plein écran.
    *   **Enregistrement** : la section Installation et l'item 60 disent tous deux « action différée élevée qui lance `regsvr32.exe /s` (donc `DllRegisterServer`) ».
    *   **Chemins** : le filtre est dans `C:\Program Files\ShareMyDesktop\camera\` partout.
    *   **Journal du filtre** : `camera-<exe>-<pid>.log` partout.
    *   **Item 9** : « copie du document approuvé (fait) ».
    *   **Ligne 731** : « Le dépôt ne contient que la documentation : tous les fichiers de code sont à créer. »
    *   **Ligne 797** : les cas sans image « indisponible » sont repris de la table état × événement.

### [Issue 17] [`zoom_out`, `implementation_readiness`, `codebase_details`] - Severity: Major (A17)
*   **Affected Scope:** [Lines 703-1315](sharemydesktop.md#L703-L1315)
*   **Discrepancy Description:** Remplacer le détail inutile par le détail nécessaire.
    *   À retirer : le code passe-partout, les signatures et les doublons du plan.
    *   À ajouter : la détection de l'UAC, la cadence du filtre, le fork de Softcam épinglé fichier par fichier, le détail WiX (`CustomAction`, retour arrière, signature avant l'empaquetage), le schéma des réglages et le texte des messages d'erreur.
*   **Rationale:** Le plan est trop détaillé là où ce n'est pas utile, et trop vague là où l'implémenteur ne doit rien décider.
*   ***AI Suggestion:*** PROPOSE FIX
*   ***Justification:*** Le constat est exact. La détection de l'UAC est traitée par l'issue 1, et les doublons par l'issue 16. Il reste à ajouter le reste. Une limite : la liste exacte des fichiers de Softcam ne peut pas être vérifiée sans accès au dépôt (les noms ont été écrits de mémoire) ; elle sera figée au jalon 1.
*   ***Proposed Edit:***
    *   **Cadence du filtre** (item 16) : `FillBuffer` attend l'échéance suivante (n × 416 667 unités de 100 ns depuis le démarrage du flux) sur l'horloge de référence du graphe. Si une échéance est manquée, l'image n'est pas rattrapée.
    *   **Softcam** : le commit est épinglé au jalon 1. La liste « fichier d'origine → repris, modifié ou supprimé » est inscrite dans `THIRD_PARTY_NOTICES.md` et dans ce document à la fin du jalon 1.
    *   **WiX** (item 60) :
        *   `CustomAction` `RegisterFilter` (`Execute="deferred"`, `Impersonate="no"`, `Return="check"`) après `InstallFiles` ;
        *   `RollbackRegisterFilter` et `UnregisterFilter` avant `RemoveFiles` ;
        *   les fichiers sont signés avant l'empaquetage, puis le MSI est signé.
    *   **Réglages** (item 44) : schéma JSON avec les types et les valeurs par défaut (`version: 1`, `hotkey: "Ctrl+Alt+Shift+S"`, `chosenImagePath: null`, `lastMonitorDeviceName: null`, `firstScreenTipShown: false`, `logLevel: "Information"`).
    *   **Messages** (item 57) : tableau « raison → texte affiché » pour chaque `UnavailableReason`, chacun en trois parties : ce qui s'est passé, ce que voient les autres, quoi faire.
    *   **À retirer** : les signatures C# détaillées des items 28 et 31 (elles découlent de la table du contrat), et les répétitions des seuils (renvoi vers la table).

### [Issue 18] [`comprehension`, `implementation_readiness`] - Severity: Major (A18)
*   **Affected Scope:** [Lines 1259-1350](sharemydesktop.md#L1259-L1350)
*   **Discrepancy Description:** Le plan de test ne couvre pas les chemins de sûreté : `StaticFrames`, `FramePipeline`, journaux, `NeutralFrame`, `SessionWatcher`, seqlock concurrent. Il manque aussi la structure des tests C++ (bibliothèque statique) et la liste des aides de test.
*   **Rationale:** Ce sont précisément les chemins qui portent G3.
*   ***AI Suggestion:*** PROPOSE FIX
*   ***Justification:*** Le constat est exact.
*   ***Proposed Edit:***
    *   **Tests ajoutés :**
        *   `StaticFramesTests` : image servie pour chaque état ; égalité avec `neutral_nv12.bin`.
        *   `FramePipelineTests` (source, horloge et écrivain factices) : aucune image d'écran après `Stop` ; `SourceStalled` émis selon la règle du pointeur ; republication sans source.
        *   `SessionWatcherTests` : traduction des messages simulés en événements.
        *   `FileLoggerTests` : rotation.
        *   Tests C++ `NeutralFrameTests` (ressource absente → gris uni) et `CameraLogTests` (désactivation silencieuse).
        *   Test seqlock à deux fils : l'écrivain publie en continu, le lecteur vérifie un motif écrit dans chaque image, et aucune image déchirée n'est acceptée.
    *   **Structure** : les tests C++ se lient à `ShareMyDesktop.Camera.Core` (issue 5).
    *   **Aides de test** : `FakeClock`, `FakeFrameSource`, `FakeSessionEvents`, `InMemoryRing` (anneau sur un tableau d'octets, sans objet nommé).

### [Issue 19] [`comprehension`, `design_critic`, `structural`, `style`] - Severity: Major (A19, partie documentaire)
*   **Affected Scope:** [Lines 51-64](sharemydesktop.md#L51-L64), [170-172](sharemydesktop.md#L170-L172), [490](sharemydesktop.md#L490), [513](sharemydesktop.md#L513), [522-525](sharemydesktop.md#L522-L525), [600-616](sharemydesktop.md#L600-L616), [800](sharemydesktop.md#L800)
*   **Discrepancy Description:** Remplacer « prouvé » par « observé ». Lier ou résumer `concepts_brief.md`, « le brief » et Softcam. Retirer la mention de `design_draft.md`.
*   **Rationale:** Le lecteur ne peut pas vérifier les sources citées.
*   ***AI Suggestion:*** PROPOSE FIX
*   ***Justification:*** Le constat est exact. Le brief existe à la racine du dépôt, et Softcam a un dépôt public.
*   ***Proposed Edit:***
    *   « prouvé » / « testé » devient « observé sur les postes de l'entreprise ».
    *   Nouvelle section « Additional Resources » (prévue par le modèle) :
        *   [`concepts_brief.md`](../../concepts_brief.md) (idéation, 2026-12-17) ;
        *   Softcam : `https://github.com/tshino/softcam` (MIT) ;
        *   les rapports de revue de ce dossier.
    *   « le brief » renvoie vers ce lien.
    *   Item 9 : la mention de `design_draft.md` est retirée.

### [Issue 20] [`comprehension`, `design_critic`] - Severity: Major (A19, partie preuves)
*   **Affected Scope:** [Lines 51-64](sharemydesktop.md#L51-L64)
*   **Discrepancy Description:** Décrire le test à 2 et 4 flux : système, version de Teams, méthode.
*   **Rationale:** La lisibilité est l'hypothèse dont dépend tout le produit.
*   ***AI Suggestion:*** ESCALATE
*   ***Justification:*** Vous m'avez seulement dit « on voit bien (test 20–24 fps min) ». Les conditions du test (version de Windows, version de Teams, résolution des écrans, nombre de participants réels, réseau) ne figurent dans aucun fichier et ne sont connues que de vous.
*   ***Proposed Edit:***
    *   Location : The Problem, paragraphe « Ce que l'on perd en passant par une webcam ».
    *   Change : ajouter une phrase avec les conditions que vous donnerez. Sans elles, écrire « test informel, conditions non consignées ; refait selon le critère de lisibilité du jalon 1 ».
<!--
Microsoft Teams 26304.1215.5447.8183
windows 11 26300.10253
2 écrans 1920x1080
2 participants
-->

### [Issue 21] [`zoom_out`] - Severity: Major (A20)
*   **Affected Scope:** [Lines 447-450](sharemydesktop.md#L447-L450), [1125-1130](sharemydesktop.md#L1125-L1130)
*   **Discrepancy Description:** Pour le journal de l'application, utiliser un récepteur de fichiers existant plutôt qu'un fournisseur écrit pour l'occasion.
*   **Rationale:** La rotation et l'écriture asynchrone sont déjà résolues ailleurs.
*   ***AI Suggestion:*** PROPOSE FIX
*   ***Justification:*** Le constat est exact. Une dépendance tierce coûte moins qu'un code de rotation maison à maintenir.
*   ***Proposed Edit:***
    *   Location : Journal de l'application ; item 45.
    *   Change : `Serilog.Extensions.Logging.File` (branché sur `ILoggerFactory` ; limite de 5 Mo par fichier, 5 fichiers gardés). L'item 45 `FileLoggerProvider.cs` est supprimé et remplacé par la configuration de `App.xaml.cs`. `THIRD_PARTY_NOTICES.md` cite Serilog (Apache-2.0).

### [Issue 22] [`implementation_readiness`, `codebase_details`] - Severity: Major (A22)
*   **Affected Scope:** [Lines 72-76](sharemydesktop.md#L72-L76), [324-329](sharemydesktop.md#L324-L329), [467-470](sharemydesktop.md#L467-L470)
*   **Discrepancy Description:** Rendre visible un filtre de version incompatible (préfixe d'en-tête figé et statut écrit par le filtre), pour que l'écran « État » puisse dire « fermer Teams ».
*   **Rationale:** Après une mise à jour, l'ancien filtre reste chargé dans Teams.
*   ***AI Suggestion:*** PROPOSE FIX
*   ***Justification:*** Le constat est exact. Il est couvert par les champs `filterProtocolMajor`, `status` et `filterVersion` de la table des lecteurs (issue 3).
*   ***Proposed Edit:***
    *   Location : Contrat « Versions » ; écran « État » (item 54) ; table des messages.
    *   Change :
        *   Les 16 premiers octets de l'en-tête (`magic` à `totalSize`) ne changeront jamais, quelle que soit la version.
        *   Un filtre de version majeure différente écrit `status = 1` dans sa case s'il peut l'ouvrir.
        *   L'écran « État » affiche alors : « Une ancienne version de la caméra est encore chargée dans <processus>. Fermez Teams ou le navigateur, puis rouvrez-le. »

### [Issue 23] [`inventive_catalyst`] - Severity: Major (A21)
*   **Affected Scope:** [Lines 66-70](sharemydesktop.md#L66-L70), [142-143](sharemydesktop.md#L142-L143), [589-596](sharemydesktop.md#L589-L596)
*   **Discrepancy Description:** Évaluer la capture d'une fenêtre avec le sélecteur natif (`GraphicsCapturePicker`) face au risque de fuite, ou consigner pourquoi elle est différée.
*   **Rationale:** Une fenêtre montre moins de données sensibles qu'un moniteur entier.
*   ***AI Suggestion:*** CONTEST
*   ***Justification:*** La raison du report est consignée dans le document : Non-Goals l. 142-143 (« Un moniteur entier suffit, comme dans le partage Teams »), Alternative K l. 589-596 (« le besoin est la simultanéité ; un moniteur entier suffit en version 1 ») et Future Improvements (« Capture d'une fenêtre ou d'une zone »). L'Alternative K reconnaît déjà l'avantage en matière de fuite (« une fenêtre ou une zone montrerait moins de données sensibles »).
<!-- Capture de fenetre en v2 -->
*   ***Proposed Edit:*** aucun.

### [Issue 24] [`zoom_out`, `structural`, `implementation_readiness`] - Severity: Nit (A23)
*   **Affected Scope:** divers
*   **Discrepancy Description:** Simplifier : retirer la version mineure du protocole, l'export de test `SmdGetLayoutInfo` de la DLL de production, `Strings.resx` et `ScreenTipWindow` ; regrouper les alternatives F à J ; fusionner G et K avec les Non-Goals.
*   **Rationale:** Moins de surface.
*   ***AI Suggestion:*** DECLINE
*   ***Justification:*** Nit. La version mineure sert la compatibilité dans les deux sens entre un filtre rarement mis à jour et l'application. `Strings.resx` est le moyen standard d'avoir les textes en français hors du code. Le conseil d'usage répond à l'effet de récursion relevé dans le brief.

### [Issue 25] [`zoom_out`, `design_critic`] - Severity: Nit (A24)
*   **Affected Scope:** [Lines 580-645](sharemydesktop.md#L580-L645), [1100-1106](sharemydesktop.md#L1100-L1106)
*   **Discrepancy Description:** Compléter les alternatives : DXGI Desktop Duplication, arguments de WPF face à WinForms, `SystemEvents.SessionSwitch`.
*   **Rationale:** Des alternatives sérieuses manquent.
*   ***AI Suggestion:*** PROPOSE FIX (DXGI Desktop Duplication seulement)
*   ***Justification:*** C'est un Nit, mais Desktop Duplication est la seule autre API de capture moderne, et elle n'est pas citée. Les arguments WPF/WinForms figurent déjà dans l'Alternative P. `SessionSwitch` dépend d'une fenêtre WinForms cachée et ne détecte pas le bureau sécurisé de l'UAC, ce qui n'apporte rien.
*   ***Proposed Edit:*** ajouter une « Alternative S : DXGI Desktop Duplication ».
    *   *Pros* : disponible depuis Windows 8, livre les zones modifiées.
    *   *Cons* : pas de bordure de rappel, le pointeur est à dessiner soi-même, et l'accès est perdu à chaque changement de mode ou de bureau.
    *   *Rejected by author* : la bordure native et le pointeur intégré de Windows.Graphics.Capture évitent du code et servent de rappel.

### [Issue 26] [`design_critic`, `implementation_readiness`] - Severity: Nit (A25)
*   **Affected Scope:** divers
*   **Discrepancy Description:** Points techniques mineurs :
    *   dossier `System/` → `Platform/` ;
    *   ajout de la raison `CameraAccessDenied` ;
    *   purge des journaux du filtre ;
    *   `AnalysisLevel` fixé ;
    *   icône cachée dans le menu de débordement de Windows 11 ;
    *   minuterie nommée ;
    *   MSI rétrogradable ;
    *   caviardage du diagnostic (`chosenImagePath`, noms de machine) ;
    *   Bureau redirigé vers OneDrive.
*   **Rationale:** Robustesse et confidentialité.
*   ***AI Suggestion:*** PROPOSE FIX (quatre points) ; DECLINE (le reste)
*   ***Justification:*** Quatre points comptent pour les objectifs :
    *   l'icône rangée dans le débordement de Windows 11 affaiblit l'indicateur de G4 ;
    *   le diagnostic peut exposer des chemins et des noms de machine ;
    *   le Bureau redirigé vers OneDrive envoie le fichier dans le nuage, ce qui contredit « rien sur le réseau » ;
    *   `CameraAccessDenied` est utilisé par la table état × événement.

    Le reste relève de la forme.
*   ***Proposed Edit:***
    *   **Conseil d'usage**, au premier lancement : « épingler l'icône dans la barre des tâches », avec un lien vers les paramètres de la barre des tâches.
    *   **Diagnostic** : le chemin de l'image choisie est remplacé par son seul nom de fichier ; les noms de machine et d'utilisateur sont remplacés par `<machine>` et `<user>`.
    *   **Destination du diagnostic** : `%LOCALAPPDATA%\ShareMyDesktop\diagnostics\`, puis ouverture de l'Explorateur sur le fichier (au lieu du Bureau).
    *   **Raison** `CameraAccessDenied` ajoutée.

### [Issue 27] [`comprehension`, `design_critic`, `structural`, `implementation_readiness`] - Severity: Nit (A26)
*   **Affected Scope:** divers
*   **Discrepancy Description:** Forme : terminologie unique, qualificatifs non mesurés, redondances, renvois internes, place des Open Questions et des NFR, coupures de lignes, métadonnées.
*   **Rationale:** Lisibilité.
*   ***AI Suggestion:*** DECLINE
*   ***Justification:*** Nit. La scission de CUJ 3 et les renvois les plus utiles sont déjà couverts par les issues 16 et 17.
