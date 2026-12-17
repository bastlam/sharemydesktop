# Goldfish Review Report — Étape 9 : préparation à l'implémentation (Implementation Readiness)

**Target:** `docs/designs/sharemydesktop.md` (`703-1357`, DetailedRange)
**Mode :** consolidé (une seule passe). **Standard :** `implementation-readiness-standard` (implementation_readiness, codebase_details) ; aucun (style). **Contexte :** aucun fichier supplémentaire (le dépôt ne contient pas encore de code).

## Reviewer Status

| Reviewer | Status |
| --- | --- |
| `implementation_readiness` | completed |
| `codebase_details` | completed |
| `style` | completed |

Bilan après dédoublonnage : 5 🔴 Blocker, 14 🟡 Major, 12 🟢 Nit. Verdict commun aux deux relecteurs techniques : **le plan n'est pas prêt**, car il laisse à l'implémenteur des décisions que le standard interdit (« zéro décision »).

Points que `codebase_details` a vérifiés et jugés exacts : `CreateForMonitor` dès 1903 ; `CreateFreeThreaded` ; `IsCursorCaptureEnabled` à partir de 2004 ; bordure jaune par défaut ; `GraphicsCaptureItem.Closed` à la perte du moniteur ; `MediaCapture` en `SharedReadOnly` avec `MediaFrameReader` en `Bgra8` ; `Stopwatch.GetTimestamp()` qui utilise QPC ; `CLSID_VideoInputDeviceCategory` et `IFilterMapper2` ; tailles 1 382 400 octets (NV12) et 3,7 Mo (BGRA).

## Prioritized Findings (Blockers -> Major -> Nits)

### IR-B1. Relancer l'application échoue tant que Teams garde la caméra ouverte - Severity: Blocker
* **Reviewer Lens:** `codebase_details`
* **Affected Scope:** `Lines 890-893, 970-972, 1111` (conception l. 294-297)
* **Discrepancy Description**: `FrameRingWriter` crée l'objet avec `MemoryMappedFile.CreateNew` et échoue s'il existe déjà. Or le filtre chargé dans Teams garde son handle, donc l'objet nommé survit à la fermeture ou au plantage de l'application. À la relance, `CreateNew` lève une exception et l'application ne démarre pas, ou démarre sans anneau. Même si un nouvel objet était créé, le filtre resterait attaché à l'ancien, car il ne rouvre l'anneau que si l'ouverture initiale a échoué : il servirait l'image neutre pour toujours. L'utilisateur doit alors redémarrer Teams, ce qui contredit CUJ 3 et G1. (Constat vérifié par l'Elephant aux l. 970-972.)
* **Rationale & Recommendation**: Spécifier le cycle de vie : ouvrir l'objet existant ou le créer, avec une réinitialisation sûre de l'en-tête côté application. Côté filtre, détecter un `writerProcessId` changé ou un battement périmé depuis longtemps, puis fermer et rouvrir l'objet. Ajouter les tests C# et C++ du scénario « application relancée pendant qu'un lecteur est connecté ».

### IR-B2. La disposition binaire du contrat et l'algorithme des tampons ne sont pas figés - Severity: Blocker
* **Reviewer Lens:** `implementation_readiness` (Blocker), `codebase_details` (Major)
* **Affected Scope:** `Lines 780-786, 827-836, 894-896, 960-977, 1283-1287`
* **Discrepancy Description**: Il manque les champs, les types, les offsets, le remplissage, la valeur de `SMD_MAGIC`, la largeur des compteurs (alignement sur 8 octets requis pour les Interlocked 64 bits), le décalage des tampons, la taille totale, les valeurs de `SmdContentKind` et l'emplacement du compteur seqlock. Le choix du tampon d'écriture (« pas le dernier publié ») laisse deux candidats : si l'écrivain prend le tampon de repli du lecteur, la lecture peut être déchirée. Les barrières mémoire côté C# ne sont pas précisées.
* **Rationale & Recommendation**: Joindre la table complète (nom, type, offset, taille, valeurs) et l'algorithme déterministe d'écriture et de lecture, par exemple `(latestSequence+1) % 3` avec la correspondance séquence → tampon.

### IR-B3. La table état × événement de la machine à états n'est pas fournie - Severity: Blocker
* **Reviewer Lens:** `implementation_readiness` (Blocker), `codebase_details` (Major) ; recoupe CO-9, CR-M13
* **Affected Scope:** `Lines 986-1004, 1267-1273`
* **Discrepancy Description**: Le plan renvoie à une table « écrite en commentaire » par l'implémenteur. Restent ouverts : sortie de `Unavailable` pour chaque raison (moniteur perdu, GPU recréé — aucun événement `DeviceRecreated`), choix d'une source pendant `Unavailable`, chevauchement verrouillage/UAC, `SourceStarted` tardif après `Stop`, `SourceFailed` en `Neutral`, émetteur et période de `ReadersChanged`, choix de l'écran avec 0 lecteur, événement de changement d'affichage. Les tests de l'item 62 ne sont pas écrivables sans elle.
* **Rationale & Recommendation**: Joindre la matrice complète : état, événement, état suivant, source active, image servie.

### IR-B4. Dépendances, versions et interop non fixées - Severity: Blocker
* **Reviewer Lens:** `implementation_readiness` (Blocker), `codebase_details` (Major)
* **Affected Scope:** `Lines 738-761, 951-958, 1013-1040, 1153-1159, 1238-1243, 1261-1265, 1303-1306`
* **Discrepancy Description**: Aucune version pour Vortice.*, H.NotifyIcon.Wpf, `Microsoft.Extensions.Logging.Abstractions`, xUnit, coverlet, GoogleTest et WiX v5 (avec ses extensions), ni pour le SDK dans `global.json`. La gestion centralisée des paquets n'est pas prévue. Core décode des PNG via WIC sans dépendance déclarée. Les interops ne sont pas décrites : `CreateDirect3D11DeviceFromDXGIDevice`, `IDirect3DDxgiInterfaceAccess`, `IGraphicsCaptureItemInterop`, et le choix entre `LibraryImport` et CsWin32 pour Win32.
* **Rationale & Recommendation**: Fixer chaque paquet et sa version (`Directory.Packages.props`), nommer la bibliothèque de décodage d'image et décrire les interops.

### IR-B5. Les jalons ne sont pas reliés aux fichiers, ne se construisent pas isolément, et le build C++/C# est sous-spécifié - Severity: Blocker
* **Reviewer Lens:** `implementation_readiness` (Blocker), `codebase_details` (Major) ; recoupe ZO-M3
* **Affected Scope:** `Lines 709-727, 740-761, 849-851, 941-947, 1264, 1319-1324`
* **Discrepancy Description**: Les 66 items n'ont pas de jalon. Le jalon 1 a besoin de `neutral_nv12.bin`, donc de `NeutralFrameGen`, donc de `Nv12Converter`, qui est au jalon 2. `CameraLog` (jalon 5) est nécessaire dès le jalon 1. Il n'y a aucune voie d'enregistrement du filtre avant le MSI du jalon 6. Le build pose plusieurs problèmes :
  * `msbuild` est lancé sans `-restore` ;
  * l'ordre C# → C++ et la commande d'appel de `NeutralFrameGen` ne sont pas définis ;
  * `/W4 /WX /analyze` cassera sur les BaseClasses ;
  * CA1416 ne reconnaît pas `ApiInformation` comme garde, il faut `OperatingSystem.IsWindowsVersionAtLeast` ;
  * `dotnet format` échoue sur une solution qui contient un vcxproj ;
  * la couverture n'est pas collectée ;
  * `dotnet test` ne construit pas la DLL C++ dont il a besoin.
* **Rationale & Recommendation**: Étiqueter chaque fichier par jalon et corriger l'ordre. Ajouter un script d'enregistrement pour le développement. Compiler les BaseClasses en bibliothèque statique avec avertissements réduits. Décrire la chaîne de build complète.

### IR-M1. Concurrence, propriété des textures et ordre du `Stop` - Severity: Major
* **Reviewer Lens:** `implementation_readiness`, `codebase_details` ; recoupe IC-2, CR-M4
* **Affected Scope:** `Lines 1000-1029, 1051-1056, 1090-1098`
* **Discrepancy Description**: `TryGetLatest(out ID3D11Texture2D)` ne dit pas qui possède la texture. Avec WGC, `Direct3D11CaptureFrame` doit être libéré, et un pool de 2 tampons s'affame vite. Le contexte immédiat D3D11 est partagé entre le rappel WGC et le pipeline, sans `SetMultithreadProtected`. Le `Stop` passe par la file et peut attendre un `StopAsync` lent. Rien n'impose de publier l'image neutre d'abord ni d'invalider la « dernière image convertie ». La minuterie n'est pas nommée, et ni le `RowPitch` de `Map` ni l'alignement pair du letterbox ne sont traités.
* **Rationale & Recommendation**: Copier la surface à la réception. Décrire le modèle de threads. Imposer « image neutre publiée avant l'arrêt de la source », avec un test.

### IR-M2. Accès des hôtes sandboxés et format NV12 : aucun plan B avant le jalon 1 - Severity: Major
* **Reviewer Lens:** `implementation_readiness` (B3, M8), `codebase_details` (5) ; recoupe CR-M2, CR-M8
* **Affected Scope:** `Lines 711-716, 890-899, 1312-1313`
* **Discrepancy Description**: Si l'ouverture en écriture est refusée (intégrité basse, AppContainer), le filtre lit « sans case » et l'application compte 0 lecteur, puis repasse en `Neutral` alors que Teams lit toujours. Aucun descripteur de sécurité n'est fixé. Aucun repli n'est prévu si le NV12 est refusé.
* **Rationale & Recommendation**: Fixer le SDDL et l'ordre de repli (SDDL explicite, second type de média, ou périmètre réduit à Teams) avant le jalon 1. Distinguer « 0 lecteur » de « lecteur non comptable ».

### IR-M3. Table des lecteurs : une case par PID ne distingue pas les instances - Severity: Major
* **Reviewer Lens:** `codebase_details`
* **Affected Scope:** `Lines 897-899` (conception l. 319-322)
* **Discrepancy Description**: Plusieurs instances du filtre dans un même processus partagent la même case. Quand l'une la libère, elle efface aussi l'autre, ce qui donne un faux 0 lecteur et un retour à `Neutral`.
* **Rationale & Recommendation**: Utiliser comme clé le PID plus un identifiant d'instance.

### IR-M4. Le filtre n'a pas de cadence ni de détails DirectShow - Severity: Major
* **Reviewer Lens:** `codebase_details`, `implementation_readiness`
* **Affected Scope:** `Lines 858-871, 886-899, 919-926`
* **Discrepancy Description**: Le plan ne dit pas comment `FillBuffer` cadence les images à 24 i/s (attente, `IReferenceClock`, `Pause` et `Stop`). Sans attente, la broche tourne à vide ; avec une mauvaise attente, elle bloque Teams. Absents aussi : `PIN_CATEGORY_CAPTURE` via `IKsPropertySet`, `biHeight` et `biSizeImage`, allocateurs, horloge de comparaison du critère « Stale », et ce qui change dans les fichiers « adaptés de Softcam ».
* **Rationale & Recommendation**: Décrire pas à pas la boucle de production du filtre.

### IR-M5. Fork de Softcam non cadré - Severity: Major
* **Reviewer Lens:** `implementation_readiness`, `codebase_details`
* **Affected Scope:** `Lines 838-877`
* **Discrepancy Description**: Aucun commit n'est épinglé. Le glob `baseclasses/*` porte sur du code non généré. « Create » puis « Delete après copie » se contredisent. Le reste de l'arborescence de Softcam n'est pas traité.
* **Rationale & Recommendation**: Épingler le commit et lister chaque fichier conservé. Ne pas copier ce qui sera supprimé.

### IR-M6. Aucune lecture de l'anneau côté C# pour l'aperçu, l'écran « État » et le diagnostic - Severity: Major
* **Reviewer Lens:** `implementation_readiness`, `codebase_details`
* **Affected Scope:** `Lines 966-977, 1132-1141, 1191-1204`
* **Discrepancy Description**: Seul `FrameRingWriter` existe. Aucun lecteur ni convertisseur NV12 → BGRA n'est prévu, et la période d'interrogation de `CountActiveReaders` n'est pas donnée.
* **Rationale & Recommendation**: Ajouter `FrameRingInspector` (ou un lecteur C#), un convertisseur `Nv12ToBgra` et les périodes d'interrogation.

### IR-M7. `ImageSource` et `StaticFrames` incohérents avec `IFrameSource` et les ressources - Severity: Major
* **Reviewer Lens:** `codebase_details` (12), `implementation_readiness` (M4)
* **Affected Scope:** `Lines 955-958, 1009-1011, 1034-1040, 1080-1088, 1153-1159`
* **Discrepancy Description**: `IFrameSource` livre du BGRA sur le GPU, mais `ImageSource` produit du NV12 sur le processeur. Le plan ne dit pas qui fait le letterbox ni comment le pipeline publie cette image. Les PNG sont embarqués dans le csproj de l'App, alors que c'est Core qui les charge, ce qui casse les tests sans interface. L'égalité entre `neutral_nv12.bin` et `StaticFrames` n'est pas testée.
* **Rationale & Recommendation**: Définir un type de sortie « image NV12 prête » ou passer par le GPU. Embarquer les PNG dans Core. Ajouter un test d'égalité.

### IR-M8. Détection du bureau sécurisé (UAC) non spécifiée - Severity: Major
* **Reviewer Lens:** `implementation_readiness` ; recoupe CR-B2
* **Affected Scope:** `Lines 1100-1106`
* **Discrepancy Description**: `EVENT_SYSTEM_DESKTOPSWITCH` ne distingue pas l'UAC, Ctrl+Alt+Suppr et le verrouillage. Le plan ne dit pas comment décider (par exemple avec `OpenInputDesktop`). La déconnexion et les changements d'affichage ne sont reliés à aucun événement.
* **Rationale & Recommendation**: Écrire l'algorithme et la table de traduction événement système → `BroadcastEvent`.

### IR-M9. Reprise après une défaillance du GPU ou du processeur vidéo - Severity: Major
* **Reviewer Lens:** `codebase_details`
* **Affected Scope:** `Lines 1051-1070`
* **Discrepancy Description**: `ID3D11VideoProcessor` est absent sur certaines machines (VM, WARP, vieux Intel). La raison renvoyée n'est pas définie. Restent aussi non définis le choix de l'adaptateur sur un portable hybride, le `BindFlags` et la recréation du processeur vidéo quand la taille de la source change.
* **Rationale & Recommendation**: Définir le chemin d'échec et la raison associée. Préciser l'adaptateur.

### IR-M10. Installateur WiX sous-spécifié - Severity: Major
* **Reviewer Lens:** `implementation_readiness`, `codebase_details`
* **Affected Scope:** `Lines 776, 1238-1257`
* **Discrepancy Description**: Attributs de `CustomAction` (`Execute`, `Impersonate`, `Return`) et rollback ; `regsvr32` 64 bits (`System64Folder`) ; échec silencieux avec `/s` ; désenregistrement lors d'un `MajorUpgrade` ; Restart Manager (qui ferme des applications sans les « proposer ») ; inclusion de centaines de fichiers publiés ; extensions `Util` et `UI` ; `THIRD_PARTY_NOTICES.md` non installé. La signature des binaires avant l'empaquetage n'est pas prévue.
* **Rationale & Recommendation**: Détailler, ou renvoyer à un fragment `.wxs` complet. Signer l'exe et la DLL avant le MSI.

### IR-M11. Le plan de test laisse de côté les chemins critiques pour la sûreté - Severity: Major
* **Reviewer Lens:** `implementation_readiness`, `codebase_details`, `style` (8)
* **Affected Scope:** `Lines 1259-1350`
* **Discrepancy Description**: Plusieurs chemins n'ont aucun test :
  * `StaticFrames.GetFrameFor`, qui choisit entre l'image neutre et l'image « indisponible » (le cœur de G3) ;
  * `FramePipeline` (aucune republication d'une image d'écran après un échec) ;
  * `CameraLog`, `FileLoggerProvider`, `NeutralFrame`, `SessionWatcher`, `SingleInstance`, `HotkeyService` ;
  * les limites de `ImageSource` ;
  * l'écriture concurrente sous seqlock.

  `SmdGetLayoutInfo` n'a pas de signature. Les aides de test ne sont pas listées. Le C++ testé est interne à la DLL : il faut une bibliothèque statique, et l'adaptateur GoogleTest pour `vstest` n'est pas précisé. Aucune méthode ne mesure les 200 ms. « Le reste est couvert par les essais manuels » n'est pas étayé.
* **Rationale & Recommendation**: Compléter les cas avec les valeurs attendues, décrire la mesure de la latence et la structure des projets de test.

### IR-M12. Critères des jalons 1 et 2 non chiffrés, et aucune branche de repli - Severity: Major
* **Reviewer Lens:** `implementation_readiness` (M7, M8), `style` (1, 2) ; recoupe CR-M11
* **Affected Scope:** `Lines 711-720, 1337-1342`
* **Discrepancy Description**: « Le budget G9 est inscrit dans ce document » est une décision reportée. « Lisibilité à 2 puis 4 flux » n'a pas de seuil. Le levier « conversion sur le GPU » n'a aucun fichier. Le plan ne dit pas quoi faire si le jalon 1 échoue.
* **Rationale & Recommendation**: Donner la métrique, la règle de décision et les fichiers touchés par chaque repli.

### IR-M13. Réglages, textes et identification des moniteurs laissés ouverts - Severity: Major
* **Reviewer Lens:** `implementation_readiness` (M9), `codebase_details` (23, 27)
* **Affected Scope:** `Lines 1042-1045, 1115-1123, 1206-1224`
* **Discrepancy Description**: Le schéma de `AppSettings` (types, valeurs par défaut, format de `hotkey`) n'est pas donné, ni le comportement si l'image choisie est introuvable ou refusée. Aucun `MonitorId` stable n'est défini. Les textes français des 7 raisons (« ce qui s'est passé, ce que voient les autres, quoi faire ») ne sont pas rédigés, alors qu'ils sont indispensables au CUJ 5. `chosenImagePath` dans le diagnostic peut révéler le nom d'utilisateur.
* **Rationale & Recommendation**: Fournir le schéma JSON, la liste des chaînes avec leurs clés et les comportements d'erreur.

### IR-M14. Affirmation d'état courant fausse et fichiers manquants - Severity: Major
* **Reviewer Lens:** `codebase_details` (3), `implementation_readiness` (N1) ; recoupe ZO-M1
* **Affected Scope:** `Lines 731, 797-800`
* **Discrepancy Description**: « Seul `concepts_brief.md` existe » est faux : ce document existe déjà. L'item 9 (« Create, copie de `design_draft.md` ») n'a pas d'objet. Fichiers manquants : `.gitignore`, `Directory.Packages.props`, script d'enregistrement pour le développement.
* **Rationale & Recommendation**: Corriger l'état courant, retirer l'item 9 et ajouter les fichiers manquants.

### Nits
* **IR-N1 (`codebase_details`) :** un dossier `System/` dans Core crée l'espace de noms `ShareMyDesktop.Core.System`, qui masque `System`. Le renommer en `Platform/` (l. 1100-1113).
* **IR-N2 (`codebase_details`) :** `CameraBusy` mélange « occupée » et « accès refusé » (autorisation caméra de Windows). Ajouter `CameraAccessDenied` (l. 1030).
* **IR-N3 (`codebase_details`) :** `SmdGetLayoutInfo` est censé servir au diagnostic, mais rien ne l'appelle (l. 925-926).
* **IR-N4 (`codebase_details`) :** les journaux du filtre ne sont jamais purgés, et plusieurs instances écrivent dans le même fichier sans synchronisation. Le nommage de la rotation de l'application est ambigu (l. 911-918, 1129-1130).
* **IR-N5 (`codebase_details`, `implementation_readiness`) :** l'écouteur de `Local\ShareMyDesktop.Activate` n'est pas assigné. H.NotifyIcon a besoin de `ShutdownMode` et de `ForceCreate`. Sous Windows 11, l'icône peut rester dans le menu de débordement, ce qui affaiblit G4 (l. 1108-1113, 1167-1173).
* **IR-N6 (`codebase_details`) :** « minuterie haute résolution » non nommée, et aucune correction de la dérive à 41,67 ms (l. 1093).
* **IR-N7 (`implementation_readiness`, `codebase_details`) :** les actifs graphiques (logo, couleurs, police) ne sont pas spécifiés, et personne n'est désigné pour fournir le logo (l. 804-823).
* **IR-N8 (`implementation_readiness`) :** `AnalysisLevel latest` avec `TreatWarningsAsErrors` casse à chaque nouveau SDK. Le partage de la version 1.0.0 vers le `.rc` et le MSI n'est pas décrit (l. 744-761).
* **IR-N9 (`implementation_readiness`) :** la matrice de test (Windows 11 et Windows 10 22H2) n'exécute jamais les chemins de repli des API absentes de 1903 (l. 1332).
* **IR-N10 (`style`) :** des renvois n'ont pas de cible : « transitions décrites dans le plan technique », « parcours CUJ 1 à 5 » (l. 998, 1178, 1342). « Garantit » (l. 945-946) est à nuancer, à cause du repli gris uni.
* **IR-N11 (`style`) :** des termes flottent pour des notions différentes : « image neutre », « image statique », « image fixe ». « Lecteurs » se confond avec `FrameRingReader`.
* **IR-N12 (`style`) :** formulations vagues ou redondantes :
  * « bande de fonctionnalités actuelle » (l. 754) ;
  * « se distingue nettement » (l. 822) ;
  * « erreur claire » (l. 972) ;
  * « Visual Studio 2022 » répété (l. 738, 1318) ;
  * le conditionnel « si incluses par Softcam » contredit l. 853 (l. 774-775) ;
  * le contrôle `ffmpeg` n'est rattaché à aucune décision (l. 1334-1335).
