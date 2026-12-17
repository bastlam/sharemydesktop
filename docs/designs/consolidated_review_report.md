# Rapport de revue consolidé : ShareMyDesktop

**Cible :** `docs/designs/sharemydesktop.md` (1 357 lignes). FeatureRange : 1–702. DetailedRange : 703–1357.
**Date :** 2026-12-17. **Mode :** rapport consolidé, étapes 5 → 6 → 7 → 8 → 9 sans point d'arrêt.
**Contexte fourni aux relecteurs :** aucun (le document ne contient aucun lien ; la personne n'a pas ajouté de contexte).

## Rapports par étape

| Étape | Rapport | Relecteurs (statut) | Blocker | Major | Nit |
| --- | --- | --- | --- | --- | --- |
| 5 — Vue d'ensemble initiale | [zoom_out_report.md](zoom_out_report.md) | zoom_out, inventive_catalyst (completed) | 0 | 9 | 11 |
| 6 — Compréhension | [comprehension_report.md](comprehension_report.md) | comprehension (completed) | 0 | 10 | 6 |
| 7 — Revue critique | [critic_report.md](critic_report.md) | design_critic, structural, style (completed) | 2 | 14 | 14 |
| 8 — Vue d'ensemble intermédiaire | [intermediate_zoom_out_report.md](intermediate_zoom_out_report.md) | zoom_out (completed) | 0 | 1 nouveau | 3 nouveaux |
| 9 — Préparation à l'implémentation | [implementation_readiness_report.md](implementation_readiness_report.md) | implementation_readiness, codebase_details, style (completed) | 5 | 14 | 12 |

Aucun relecteur n'a échoué. L'étape 8 n'avait aucun ajout à auditer, puisque le document n'a pas changé pendant la revue.

## Verdict

**La partie fonctionnelle (l. 1–702)** vise le bon problème, et son cœur est sobre : un contrat en mémoire partagée, un filtre « image récente, sinon image neutre » et une machine à états. Deux points bloquent pourtant l'approbation :
* la garantie centrale de G3 (« jamais d'image figée de l'écran ») n'est pas tenue si la capture se bloque sans erreur ;
* le choix de construire plutôt que d'adopter OBS ou une licence n'est pas démontré.

**Le plan d'implémentation (l. 703–1357) n'est pas prêt.** Il laisse à l'implémenteur des décisions structurantes : la disposition binaire du contrat, la table des transitions, les dépendances, l'ordre des jalons. Il contient aussi un défaut de fonctionnement : l'application ne peut pas être relancée tant que Teams garde la caméra ouverte.

Le relecteur de vue d'ensemble pousse aussi dans l'autre sens : le plan est trop détaillé là où il n'a pas besoin de l'être (boilerplate, signatures, seuils) et trop vague là où l'implémenteur ne doit rien décider (contrat, transitions). La correction n'est donc pas d'ajouter du texte partout. Il faut déplacer le détail vers les décisions qui comptent.

## Actions prioritaires

### 🔴 Blocker

| # | Action | Portée |
| --- | --- | --- |
| A1 | **Garantir l'absence d'image figée** : ajouter un chien de garde de vivacité de la source, indépendant du battement de boucle (par exemple : pas d'image alors que le bureau a changé ou que le curseur bouge → `Unavailable`). Définir, pour chaque rupture (UAC, verrouillage, moniteur perdu, DWM, GPU, veille), le signal système exact et son test. Définir « image récente » une fois pour toutes. | l. 91–104, 266–270, 302–318, 373–418, 1090–1106 |
| A2 | **Justifier le choix de construire** : dire ce qu'un OBS portable préconfiguré (scène neutre, `--startvirtualcam`, raccourci) ne couvre pas, chiffrer les licences de ManyCam ou XSplit face au coût de maintenance, et nommer le responsable de maintenance et le critère d'arrêt. | l. 49–56, 184–185, 493–511 |
| A3 | **Cycle de vie de la mémoire partagée** : ouvrir l'objet existant ou le créer (fin de `CreateNew` qui échoue). Le filtre détecte le changement d'écrivain et rouvre l'objet. Tester « application relancée pendant que Teams lit ». | l. 294–297, 890–893, 970–972 |
| A4 | **Figer le contrat binaire** : table champ / type / offset / taille, valeurs numériques, alignements, algorithme déterministe de choix du tampon, barrières mémoire. Une seule source de vérité (`smd_protocol.h`) ; le design renvoie vers elle. | l. 284–332, 780–786, 827–836, 960–977 |
| A5 | **Écrire la table état × événement** (état, événement, état suivant, source, image servie), y compris les sorties de `Unavailable` et la règle des lecteurs (voir A7). | l. 368–387, 986–1004 |
| A6 | **Rendre le plan exécutable** : un jalon par fichier, dépendances corrigées (image neutre au jalon 1 sans `Nv12Converter`, journal du filtre dès le jalon 1), script d'enregistrement du filtre pour le développement, chaîne de build C++/C# complète (restauration, ordre, BaseClasses en bibliothèque statique, garde CA1416, couverture), versions de tous les paquets et interops WinRT/D3D/WIC décrites. | l. 709–761, 849–851, 941–958, 1238–1324 |

### 🟡 Major

| # | Action | Portée |
| --- | --- | --- |
| A7 | **Trancher la règle des lecteurs** : soit la retirer de la v1 (le compteur devient un diagnostic), soit en faire un but explicite (G3 et un CUJ) en définissant le cas « 0 lecteur au choix », la pause vidéo, le débordement des 16 cases et la clé PID + instance. Les cinq étapes l'ont relevée. | l. 112–115, 319–323, 382–384, 897–899, 1272 |
| A8 | **Arrêt d'urgence hors bande** : raccourci sur un fil dédié, image neutre publiée avant l'arrêt de la source, « dernière image » invalidée, pire cas mesuré. Reformuler la promesse : les images déjà envoyées restent visibles chez les autres le temps de la latence de Teams. | l. 95–97, 202–206, 436–438, 1000–1011 |
| A9 | **Sécurité et robustesse de la section partagée** : DACL et niveau d'intégrité explicites, lecture possible sans écriture de la table, validation de la taille et de l'en-tête dans le filtre, tentatives seqlock bornées. Critère go/no-go du jalon 1 pour Teams, Edge et Chrome. | l. 286–329, 681–683, 890–899 |
| A10 | **Plans B du jalon 1** : refus du NV12 (second type de média), accès refusé à la section, journal du filtre non inscriptible dans un hôte sandboxé, Softcam non conforme. Ajouter l'hypothèse « Softcam éprouvé avec Teams » aux Open Questions. | l. 163–183, 339–352, 598–616, 711–716 |
| A11 | **Section « Risks & Mitigations »** exigée par le standard : dérive de DirectShow, hôtes durcis, EDR, fuites hors flux (toasts, HDR), mainteneur unique, limites (flux, lecteurs, 4K), re-test à chaque version de Teams et des navigateurs. | document |
| A12 | **G9 et critères des jalons chiffrés** : budget provisoire « à confirmer », métrique et règle de décision au jalon 2, méthode de mesure des délais (200 ms, 500 ms, 1 s) et de la lisibilité. | l. 124–127, 478–486, 717–720, 1337–1350 |
| A13 | **Pipeline d'image** : évaluer le NV12 produit par le `VideoProcessor` comme chemin de base mesuré au jalon 2, et le SIMD seulement si besoin. Préciser la propriété des textures WGC, le modèle de threads D3D11, `RowPitch`, l'adaptateur, l'échec du processeur vidéo, et le chemin de `ImageSource`. | l. 401–418, 618–636, 1009–1078 |
| A14 | **Découpler le build du filtre de .NET** : versionner `neutral_nv12.bin` (ou ne le régénérer que si le PNG change), et tester l'égalité avec l'image neutre de l'application. | l. 849–851, 901–907, 941–947 |
| A15 | **Lecture C# de l'anneau** pour l'aperçu, l'écran « État » et le diagnostic (`FrameRingInspector`, conversion NV12 → BGRA, période d'interrogation). | l. 1132–1141, 1191–1204 |
| A16 | **Cohérence interne** : `Unavailable` et l'image servie, l'Overview (« image neutre » ou « indisponible »), CUJ 3 (« application arrêtée » ne peut pas s'afficher), Windows 10 de 1903 à 22H2 (promesse contre matrice) et G4 qui ne doit pas reposer sur la seule bordure, chemins d'installation et `regsvr32`, noms des journaux du filtre, item 9 et « dépôt vide ». | l. 23–28, 82, 101–104, 173–176, 208–216, 349, 373–379, 459–476, 731, 797, 913, 1252–1255 |
| A17 | **Remplacer le détail inutile par le détail nécessaire** : retirer le boilerplate, les signatures et les doublons du plan (un seul endroit par sujet). Ajouter ce qui manque : détection de l'UAC, cadence du filtre, fork de Softcam épinglé fichier par fichier, WiX (`CustomAction`, rollback, signature avant l'empaquetage), schéma des réglages, textes des messages d'erreur. | l. 703–1315 |
| A18 | **Plan de test sur les chemins de sûreté** : `StaticFrames`, `FramePipeline`, journaux, `NeutralFrame`, `SessionWatcher`, seqlock concurrent ; structure des tests C++ (bibliothèque statique) ; aides de test listées. | l. 1259–1350 |
| A19 | **Preuves et références** : décrire le test à 2 et 4 flux (OS, version de Teams, méthode). Remplacer « prouvé » par « observé ». Lier ou résumer `concepts_brief.md`, « le brief » et Softcam. Retirer `design_draft.md`. | l. 51–64, 170–172, 490, 513, 522–525, 600–616, 719, 800 |
| A20 | **Journal de l'application** : utiliser un récepteur de fichiers existant plutôt qu'un fournisseur maison. | l. 447–450, 1125–1130 |
| A21 | **Évaluer la capture d'une fenêtre avec le sélecteur natif** (`GraphicsCapturePicker`) face au risque de fuite, ou consigner pourquoi elle est différée. | l. 66–70, 142–143, 589–596 |
| A22 | **Rendre visible un filtre de version incompatible** (préfixe d'en-tête figé et statut écrit par le filtre), pour que l'écran « État » puisse dire « fermer Teams ». | l. 72–76, 324–329, 467–470 |

### 🟢 Nit

| # | Action | Portée |
| --- | --- | --- |
| A23 | Simplifier : retirer la version mineure du protocole, l'export de test `SmdGetLayoutInfo` dans la DLL de production, `Strings.resx`, `ScreenTipWindow` ; regrouper les alternatives F à J ; fusionner G et K avec les Non-Goals. | divers |
| A24 | Compléter les alternatives : DXGI Desktop Duplication ; arguments de WPF face à WinForms ; `SystemEvents.SessionSwitch`. | l. 580–645, 1100–1106 |
| A25 | Points techniques mineurs : dossier `System/` → `Platform/` ; `CameraAccessDenied` ; purge des journaux du filtre ; `AnalysisLevel` fixé ; icône dans le menu de débordement de Windows 11 ; minuterie nommée ; MSI rétrogradable ; caviardage du diagnostic (`chosenImagePath`, noms de machine) ; dossier Bureau redirigé vers OneDrive. | divers |
| A26 | Forme : terminologie unique (image neutre, image d'état, image choisie ; battement ; lecteurs) ; qualificatifs non mesurés ; redondances ; renvois internes précis ; Open Questions et NFR replacées ; CUJ 3 scindé ; coupures de lignes ; métadonnées. | divers |

## Matrice de traçabilité

| Action | Constats d'origine |
| --- | --- |
| A1 | IC-1, ZO-N7 · CO-1 · CR-B2, CR-N3 · IR-M8 · style (étape 7) N7 |
| A2 | ZO-M4 · CR-B1, CR-N13 (en partie) · structural 2 |
| A3 | IR-B1 |
| A4 | ZO-N2 · CO-16 · CR-N5 · IR-B2 |
| A5 | CO-9 · CR-M13 · IR-B3 |
| A6 | ZO-M1 (en partie), ZO-M3 · IR-B4, IR-B5, IR-M14 (fichiers manquants), IR-N8 |
| A7 | ZO-N6, IC-7 · CO-2 · CR-M6 · ZO-M6 · IR-M2 (en partie), IR-M3 |
| A8 | IC-2 · CR-M4, CR-M5 · IR-M1 (ordre du `Stop`) |
| A9 | IC-6 · CO-3 · CR-M2, CR-M3 · IR-M2 |
| A10 | ZO-N8 · CR-M7, CR-M8, CR-M9 · IR-M2, IR-M12 (en partie) |
| A11 | CR-M1, CR-M12, CR-N7 · structural 1 |
| A12 | CO-5, CO-10 · CR-M11, CR-N3 (en partie) · IR-M12 · style (étape 9) 1–2 |
| A13 | ZO-M2, IC-8, ZO-N10 · IR-M1, IR-M7, IR-M9, IR-N6 |
| A14 | ZO-M3 · CR-N4 · IR-M7 · style (étape 9) 4 |
| A15 | IR-M6 |
| A16 | CO-4, CO-6, CO-8, CO-9 · CR-M10, CR-M13, CR-M14, CR-N3 · IR-M14 |
| A17 | ZO-M1, ZO-N11 · IR-M4, IR-M5, IR-M8, IR-M10, IR-M13 |
| A18 | IR-M11 · CO-10 |
| A19 | CO-7, CO-13, CO-15 · CR-M7, CR-N2 · structural 8 · style (étape 7) M4, N1, N5 · IR-M14 |
| A20 | ZO-M5 |
| A21 | IC-3 |
| A22 | IC-4 |
| A23 | ZO-N1, ZO-N2, ZO-N3, ZO-N9 · structural 3 · IR-N3 |
| A24 | ZO-N4, ZO-N5 · CR-N1 |
| A25 | CR-N6, CR-N8, CR-N9 · IR-N1, IR-N2, IR-N4, IR-N5, IR-N6, IR-N9 |
| A26 | CO-11, CO-12, CO-14 · CR-N10–N14 · structural 4–7 · IR-N10–N12 |

## Suite proposée

Traiter d'abord A1 à A7 : ils conditionnent la sûreté (G3) et la possibilité même d'implémenter. Pour classer les constats et appliquer les corrections approuvées, lancer le workflow **egm-resolve** depuis EGM Office sur `docs/designs/sharemydesktop.md`, avec ce rapport. Relancer ensuite **egm-review** sur le même fichier.
