# ShareMyDesktop — webcam virtuelle de partage d'écran

*   **Author:** Bastien Lamugniere
*   **Status:** Proposed
*   **Date:** 2026-12-17

--------------------------------------------------------------------------------

## Overview

ShareMyDesktop est une petite application Windows écrite en C# (.NET 10). Elle
est accompagnée d'un composant natif C++ minimal : un filtre DirectShow qui
apparaît comme une webcam nommée « ShareMyDesktop » dans Microsoft Teams et dans
les autres applications de visio.

L'utilisateur choisit ce que cette webcam diffuse :

*   sa vraie webcam (relayée par l'application) ;
*   un de ses moniteurs entier, pointeur de souris visible ;
*   une image : l'image neutre par défaut, ou une image qu'il a choisie.

Il peut couper la diffusion de l'écran à tout moment, par un clic ou par un
raccourci clavier global. Par défaut, et dès qu'un problème survient, la webcam
diffuse l'image neutre (ou, pour une panne technique, une image « source
indisponible »). Une icône dans la zone de notification indique que l'écran est
diffusé ; pendant la capture, Windows dessine aussi une bordure jaune autour du
moniteur capturé, en rappel.

La version 1 est en x64. Elle s'installe à partir de Windows 10 build 1903 ;
elle est testée et prise en charge sur Windows 11 et Windows 10 22H2. Les
builds Windows 10 de 1903 à 21H2 sont pris en charge « au mieux ».
L'installation est faite une fois avec les droits administrateur ; l'usage
courant n'en demande pas.

## The Problem

Dans une réunion Teams, une seule personne à la fois peut partager son écran.
Deux usages en souffrent dans l'entreprise :

*   **Comparer** plusieurs écrans : par exemple, deux collègues qui obtiennent
    des résultats différents dans le même logiciel. Aujourd'hui, ils doivent
    passer le partage de l'un à l'autre, et personne ne voit les deux écrans en
    même temps.
*   **Former** à un logiciel : chaque participant manipule sur son poste, et le
    formateur veut voir où chacun en est. Aujourd'hui, il doit demander à chacun
    de partager son écran tour à tour, ce qui arrête la séance à chaque fois.

Teams affiche en revanche plusieurs vidéos de webcam en même temps. Si l'écran
de chaque participant passe par une webcam, 2 à 4 collègues peuvent diffuser
leur écran simultanément, chacun dans sa vignette.

Les solutions existantes ne conviennent pas :

*   la caméra virtuelle d'OBS Studio fonctionne sur les postes de l'entreprise
    (observé), mais elle est trop compliquée à installer et à configurer (scènes,
    sources) pour des collègues non spécialistes ;
*   ManyCam et XSplit VCam sont des produits commerciaux, sous licence payante ;
*   le partage natif de Teams, « Prendre le contrôle » et Assistance rapide ne
    montrent qu'un écran à la fois.

**Ce que l'on perd en passant par une webcam.** Teams compresse le flux comme
une vidéo de visage et peut réduire sa résolution. Le texte fin d'un écran
1440p ou 4K devient illisible en 720p. Un test informel montre qu'à 2 flux, on
voit bien où en est chaque participant, à 20–24 images par seconde (Microsoft
Teams 26304.1215.5447.8183, Windows 11 build 26300.10253, 2 écrans 1920×1080,
2 participants ; réseau non consigné). Le cas à 4 flux n'a pas été observé : il
est vérifié au jalon 1 selon le critère de lisibilité du plan de vérification.
ShareMyDesktop sert donc à **suivre** ce que font les autres, pas à **lire**
le détail de leur écran. Pour la lecture fine, on revient au partage classique
de Teams.

**Pourquoi 720p et pas 1080p.** Essai du 17/12/2026 (Teams, même poste) : un
filtre de test proposait six formats (NV12, YUY2, I420 en 1280×720 et en
1920×1080). Teams a choisi NV12 1280×720, que le 1080p soit proposé après ou
avant le 720p. Teams demande donc du 720p à une caméra : diffuser en 1080p
demanderait de changer le protocole, le filtre et l'application sans rien
gagner dans Teams. L'essai n'a pas été conservé dans le code.

**Le risque principal pour l'utilisateur est la fuite de données.** Diffuser son
écran en continu, dans une vignette que l'on ne regarde pas, peut montrer un
courriel, un mot de passe ou un document confidentiel. La conception doit donc
rendre la diffusion de l'écran visible, explicite et facile à couper, et revenir
d'elle-même à l'image neutre en cas de doute.

**Le second risque est la panne muette.** La caméra peut ne pas apparaître dans
Teams, ou afficher du noir, pour de nombreuses raisons (enregistrement absent,
autorisation caméra de Windows, stratégie d'entreprise, moniteur débranché,
écran verrouillé). L'auteur est le seul support et n'a pas accès aux postes.
L'utilisateur doit pouvoir voir ce qui se passe et transmettre un diagnostic.

## Goals

*   **G1 — Une webcam visible.** Une caméra nommée « ShareMyDesktop » apparaît
    dans la liste des caméras du nouveau Teams (priorité 1) et de Teams web sous
    Edge et Chrome (priorité 2), sous Windows 11 et Windows 10 22H2. Son nom et
    son identifiant ne changent jamais d'une version à l'autre, pour que Teams
    retienne le choix de l'utilisateur.
*   **G2 — Trois sources dans un flux stable.** L'utilisateur bascule entre
    « Ma caméra », « Mon écran ▸ moniteur » et « Image » sans que la caméra
    disparaisse de Teams ni que son format change. Le format de sortie est fixe :
    1280×720, au moins 20 images par seconde. Chaque source est mise à l'échelle
    dans ce format, avec des bandes noires si le rapport d'aspect diffère ;
    l'image n'est jamais rognée.
*   **G3 — Sûr par défaut.** Au démarrage, la webcam diffuse toujours l'image
    neutre, même si l'écran était diffusé à la fermeture précédente. Toute
    rupture fait revenir à l'image neutre ou à une image « source
    indisponible », jamais à une image figée de l'écran. La vivacité de la
    capture est surveillée indépendamment de la boucle de production (voir
    « Détection des ruptures ») :
    *   clic sur « Arrêter » ou raccourci global : l'image publiée suivante est
        l'image neutre (cible : moins de 200 ms après l'appui, mesurée dans le
        journal) ; les autres participants peuvent encore voir l'écran pendant
        la latence de Teams, de l'ordre d'une seconde ;
    *   plus aucune application ne lit la caméra pendant 5 s alors que l'écran
        est diffusé : image neutre ;
    *   application fermée ou plantée : le filtre lui-même sert l'image neutre
        dès qu'il ne reçoit plus d'image récente (valeur cible : 500 ms sans
        image, à confirmer) ;
    *   moniteur débranché, écran verrouillé, invite UAC, mise en veille :
        image neutre ; la
        raison n'apparaît que dans l'application, jamais dans le flux ;
    *   autre échec de capture (périphérique graphique perdu, webcam perdue ou
        occupée) : image « source indisponible ».
*   **G4 — Diffusion visible.** L'indicateur qui fait foi est l'icône de la
    zone de notification : elle change d'aspect pendant la diffusion de
    l'écran, et son état est calculé à partir de l'état réel de la capture, pas
    à partir du dernier clic. La bordure jaune native de Windows autour du
    moniteur capturé est un rappel supplémentaire ; elle peut ne pas se voir
    quand un logiciel passe en plein écran.
*   **G5 — Contrôle sans quitter Teams.** Toutes les actions courantes se font
    depuis un seul menu de l'icône de la zone de notification ou par le
    raccourci global. Un petit aperçu montre ce que les autres voient.
*   **G6 — Relais de la vraie webcam.** La vraie webcam n'est ouverte que tant
    que la source « Ma caméra » est active ; son voyant ne s'allume donc jamais
    sans raison. Si le poste n'a pas de webcam, la source est grisée avec une
    explication.
*   **G7 — Diagnostic sans accès au poste.** Un journal local dans l'application
    et dans le filtre, un écran « État » (source active, images par seconde
    réelles, dernière erreur, nombre d'applications qui lisent la caméra) et un
    bouton « Exporter le diagnostic » qui produit un fichier unique, sans
    capture d'écran. Rien n'est envoyé sur le réseau.
*   **G8 — Installation propre.** Un installateur signé, une seule élévation à
    l'installation, une désinstallation qui ne laisse aucune caméra fantôme dans
    Teams.
*   **G9 — Coût acceptable.** Un écran immobile ne coûte presque rien (la
    capture ne livre une image que si l'écran change ; on répète la dernière
    image pour tenir la cadence). Budget provisoire, à confirmer au jalon 2 :
    ShareMyDesktop utilise au plus 10 % du processeur total et 20 % du moteur
    GPU 3D ou vidéo (Gestionnaire des tâches, moyenne sur 60 s), avec un écran
    4K animé à 24 i/s sur le portable le plus modeste.

## Non-Goals

*   **Une caméra Media Foundation en version 1.** La version 1 n'a que le filtre
    DirectShow. Le contrat entre l'application et le filtre est conçu pour qu'un
    composant Media Foundation puisse s'y brancher plus tard sans modifier
    l'application.
*   **Les applications 32 bits.** Le filtre est en x64 seulement ; une
    application de visio 32 bits ne verra pas la caméra.
*   **Le support garanti de « toute application ».** Seuls le nouveau Teams et
    Teams web (Edge, Chrome) sont dans la matrice de test. Les autres
    applications sont « au mieux ».
*   **La lecture fine du texte.** Pour cela, on revient au partage d'écran
    classique de Teams.
*   **La capture d'une fenêtre ou d'une zone de l'écran.** Un moniteur entier
    suffit, comme dans le partage Teams.
*   **Le son.**
*   **Un effet miroir appliqué par l'application.** Teams ne retourne que
    l'aperçu local ; on désactive « Mettre ma vidéo en miroir » dans Teams.
*   **Un cadre de rappel dessiné par l'application.** La bordure native suffit.
*   **Plusieurs caméras virtuelles sur un même poste.**
*   **La télémétrie réseau.**
*   **Le bureau à distance.** Déclaré non pris en charge (à vérifier).
*   **Un pilote noyau.**
*   **ARM64 et x86.**
*   **Windows 10 avant le build 1903**, faute de Windows.Graphics.Capture.
    Les builds 1903 à 21H2 s'installent mais ne sont pas testés.

## Open Questions

*   **Signature et accord de l'informatique.** L'installation classique avec les
    droits administrateur est acquise. Il reste à confirmer quel certificat
    signe l'installateur, le filtre et l'application (celui de l'entreprise ou
    un certificat déployé par la DSI), et que l'informatique accepte un
    composant caméra qui capture l'écran. Sans signature, SmartScreen, Smart App
    Control ou l'antivirus peuvent le bloquer.
*   **Alimentation du filtre depuis C#.** Le test OBS prouve que Teams voit une
    caméra DirectShow sur les postes de l'entreprise. Il ne prouve pas encore
    qu'un processus C# l'alimente par mémoire partagée à 20–24 i/s : c'est à
    vérifier par le premier jalon de l'implémentation.
*   **Caméra toujours présente.** Un filtre DirectShow est enregistré pour toute
    la machine : la caméra est visible dans Teams même quand ShareMyDesktop ne
    tourne pas. Elle sert alors son image neutre intégrée (« ShareMyDesktop —
    diffusion en pause »). Cela remplace la question « caméra liée
    à la session ou permanente » du brief, qui ne concernait que Media
    Foundation.
*   **Windows 10 : pointeur et bordure.** Sous Windows 10, la bordure jaune et
    le pointeur ne sont réglables par programme qu'à partir de certains builds.
    Comme on garde la bordure et le pointeur visibles par défaut, cela ne
    devrait pas poser de problème ; à vérifier sur un poste Windows 10 22H2.
*   **Poste le plus modeste.** Il faut connaître sa configuration (processeur,
    modèle de GPU, résolution des écrans) et y mesurer la charge GPU et
    processeur pour confirmer le choix « mise à l'échelle sur le GPU,
    conversion sur le processeur » et fixer le budget G9.
*   **Format NV12 dans Teams.** Vérifier que Teams et les navigateurs acceptent
    le type NV12 unique proposé par le filtre (la caméra d'OBS sert du NV12, ce
    qui le laisse penser). Plan B au jalon 1. *Résultat (17/12/2026)* : Chrome
    (webcamtests.com) créait le filtre puis l'écartait sans lancer de flux ; le
    filtre propose désormais NV12, YUY2 et I420 (voir « Formats proposés »), et
    la caméra fonctionne dans Chrome. Teams reste à vérifier.
*   **Softcam avec le nouveau Teams.** Softcam est annoncé comme utilisable
    avec Teams par son projet ; ce n'est pas vérifié. À confirmer au jalon 1
    (plan B : Alternative M).
*   **Lisibilité à 4 flux.** Seul le cas à 2 flux a été observé ; le cas à 4
    flux est vérifié au jalon 1.
*   **Responsable de maintenance et critère d'arrêt.** À nommer (par exemple :
    on arrête si Teams propose le partage simultané natif).
*   **Coût des licences ManyCam ou XSplit.** Non évalué ; à chiffrer face au
    coût de maintenance si la question du choix de construire revient.

## Critical User Journeys (CUJs)

### CUJ 1 : Montrer son écran pendant une formation

*   **Given** : ShareMyDesktop est installé et lancé ; la webcam
    « ShareMyDesktop » est choisie dans Teams ; le flux montre l'image neutre ;
    l'utilisateur a deux écrans et Teams est sur le second.
*   **When** : il choisit « Mon écran ▸ Moniteur 1 » dans le menu de l'icône.
*   **Then** : en moins d'une seconde, les autres participants voient le
    moniteur 1 dans sa vignette, pointeur visible, avec des bandes noires si le
    moniteur n'est pas en 16:9 ; la bordure jaune entoure le moniteur 1 ;
    l'icône de la zone de notification indique la diffusion.

### CUJ 2 : Couper la diffusion en urgence

*   **Given** : l'écran est diffusé et un courriel confidentiel va s'ouvrir.
*   **When** : l'utilisateur appuie sur le raccourci global d'arrêt, alors que
    Teams ou une autre application a le focus.
*   **Then** : l'image publiée suivante est l'image neutre (cible : moins de
    200 ms après l'appui, mesurée dans le journal) ; les autres participants
    peuvent encore voir l'écran pendant la latence de Teams, de l'ordre d'une
    seconde ; la bordure jaune disparaît ; l'icône revient à l'état « non
    diffusé ».

### CUJ 3a : Repli quand l'application plante

*   **Given** : l'écran est diffusé.
*   **When** : l'application plante ou est tuée.
*   **Then** : Teams ne perd pas la caméra ; le filtre sert l'image neutre au
    plus 500 ms après le dernier battement. La raison n'est visible que dans le
    journal du filtre (l'application n'est plus là pour l'afficher).

### CUJ 3b : Repli sur une rupture du système

*   **Given** : l'écran est diffusé.
*   **When** : le moniteur est débranché, l'utilisateur verrouille sa session
    ou une invite UAC s'ouvre.
*   **Then** : Teams ne perd pas la caméra et ne montre jamais une image figée
    de l'écran ; il reçoit l'image neutre. La raison est affichée dans
    l'application (icône, notification, écran « État »), jamais dans le flux.
    Au retour, l'écran n'est pas repris automatiquement.

### CUJ 4 : Passer de sa webcam à son écran sans toucher à Teams

*   **Given** : la source « Ma caméra » est active ; les autres voient le visage
    de l'utilisateur.
*   **When** : il choisit « Mon écran ▸ Moniteur 1 ».
*   **Then** : le flux passe à l'écran sans que Teams change de caméra ; la vraie
    webcam est libérée et son voyant s'éteint.

### CUJ 5 : La caméra ne marche pas chez un collègue

*   **Given** : un collègue ne voit pas la caméra dans Teams, ou voit du noir.
*   **When** : il ouvre l'écran « État », puis clique sur « Exporter le
    diagnostic » et envoie le fichier à l'auteur.
*   **Then** : l'écran « État » lui dit en français ce qui se passe et quoi
    faire ; le fichier contient les versions, le build de Windows, les
    moniteurs, les caméras vues par Windows et le journal, sans aucune capture
    d'écran.

## Technical Plan (Architecture)

### Vue d'ensemble

ShareMyDesktop a deux parties, reliées par un seul contrat : une mémoire
partagée qui contient la dernière image au format fixe (1280×720, NV12).

1.  **L'application C#** (.NET 10, WPF, x64), lancée par l'utilisateur. Elle
    capture la source choisie (moniteur, vraie webcam ou image), la met à
    l'échelle sur le GPU, la convertit en NV12 sur le processeur et l'écrit
    dans un anneau de 3 tampons en mémoire partagée.
2.  **Le filtre caméra** (C++, x64), un fork de Softcam (licence MIT, mention
    conservée) dont le protocole est remplacé par le nôtre. C'est une DLL COM
    enregistrée comme périphérique d'entrée vidéo DirectShow. Teams, Edge ou
    Chrome la chargent dans leur propre processus quand l'utilisateur choisit la
    caméra « ShareMyDesktop ». À chaque image demandée, elle copie la dernière
    image de l'anneau. Si aucune image récente n'existe, elle sert son image
    neutre intégrée.

Le filtre ne connaît ni les sources, ni l'interface, ni les règles de
confidentialité ; il applique une seule règle : « une image récente, sinon
l'image neutre ». Un futur composant Media Foundation lira le même anneau.

```text
 Processus ShareMyDesktop.App (utilisateur, C#)                     Processus Teams / Edge / Chrome
 ┌─────────────────────────────────────────────────────────────┐    ┌───────────────────────────────┐
 │ Interface WPF : icône de notification, menu, aperçu,         │    │ Pile vidéo DirectShow          │
 │ écran « État », réglages, raccourci global                   │    │        ▲                       │
 │            │ commandes                ▲ état réel            │    │        │ images NV12 720p      │
 │            ▼                          │                      │    │ ┌──────┴────────────────────┐ │
 │ ┌──────────────────────────────────────────────┐             │    │ │ Filtre ShareMyDesktop     │ │
 │ │ BroadcastController (machine à états)        │◄── événements│    │ │ (fork Softcam, C++)       │ │
 │ │ Neutre / Écran / Caméra / Image / Indispo.   │    système  │    │ │ - lit la dernière image   │ │
 │ └──────────────┬───────────────────────────────┘ (verrou,    │    │ │ - image neutre si > 500 ms│ │
 │                │ active une source             UAC, moniteur)│    │ │ - battement de lecteur    │ │
 │                ▼                                             │    │ │ - journal                 │ │
 │ IFrameSource : ScreenSource (Windows.Graphics.Capture)       │    │ └──────▲────────────────────┘ │
 │                CameraSource (MediaCapture, mode partagé)     │    └────────┼──────────────────────┘
 │                ImageSource  (WIC, décodée une fois)          │             │ lecture
 │                │ texture BGRA (GPU)                          │             │
 │                ▼                                             │   ┌─────────┴──────────────────────┐
 │ GpuScaler : D3D11 Video Processor → 1280×720 BGRA,           │   │ Mémoire partagée               │
 │             bandes noires                                    │   │ Local\ShareMyDesktop.Frames.v1 │
 │                │ copie vers texture de lecture (3,7 Mo)      │   │ en-tête versionné              │
 │                ▼                                             │   │ table des lecteurs             │
 │ Nv12Converter (processeur, SIMD) → FrameRingWriter ──────────┼──►│ 3 tampons NV12 (1,4 Mo chacun) │
 └─────────────────────────────────────────────────────────────┘   └────────────────────────────────┘
```

### Contrat en mémoire partagée (protocole v1)

Cette section fait foi. `src/protocol/smd_protocol.h` la reproduit avec des
`static_assert`, la copie C# `FrameRingLayout.cs` aussi, et `docs/protocol.md`
la recopie pour un futur composant Media Foundation.

*   **Nom** : `Local\ShareMyDesktop.Frames.v1`. Le préfixe `Local\` limite
    l'objet à la session Windows de l'utilisateur. Le filtre tourne dans
    Teams ou dans le navigateur, donc sous le même compte et dans la même
    session que l'application.
*   **Sécurité** : l'objet est créé avec un descripteur explicite (SDDL
    `D:P(A;;GA;;;<SID de l'utilisateur>)(A;;GA;;;SY)`) et le niveau
    d'intégrité moyen par défaut ; un autre utilisateur de la machine ne peut
    pas l'ouvrir. **À vérifier au jalon 1** : le processus de capture vidéo de
    Chrome et Edge (et de la WebView2 du nouveau Teams) peut ouvrir cet objet ;
    la caméra d'OBS, qui fonctionne de la même façon, le laisse penser. Plan B
    au jalon 1.
*   **Cycle de vie** : l'application ouvre l'objet s'il existe, sinon le crée
    (`MemoryMappedFile.CreateOrOpen`, taille fixe `SMD_TOTAL_SIZE`). L'objet
    peut exister parce qu'un filtre le garde ouvert alors que l'application a
    été relancée. Dans ce cas, elle vérifie `magic`, `protocolMajor` et la
    taille, puis réinitialise l'en-tête dans cet ordre :
    `writerHeartbeatQpc = 0`, tous les seqlocks à 0, `latestSequence = 0`,
    puis `writerGeneration += 1` et le nouveau `writerProcessId`. Le premier
    battement n'est écrit qu'après la première image publiée. L'instance unique
    est garantie par le mutex `Local\ShareMyDesktop.App`, pas par la création
    de l'objet. Le filtre ne crée jamais l'objet : s'il ne le trouve pas, il
    sert l'image neutre et réessaie de l'ouvrir au plus une fois par seconde.
    S'il voit `writerGeneration` changer, il abandonne sa copie en cours et
    relit `latestSequence`. Si l'en-tête devient incohérent, il ferme et
    rouvre l'objet au plus une fois par seconde.
*   **Disposition binaire** : entiers en little-endian, champs alignés sur
    leur taille, en-tête réservé de 4 096 octets. Taille totale
    `SMD_TOTAL_SIZE` = 4 096 + 3 × 1 382 400 = 4 151 296 octets.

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
| 28 | 4 | `stride` | 1280 (plans Y et UV) |
| 32 | 4 | `frameSize` | 1 382 400 |
| 36 | 4 | `frameRateNumerator` | 24 |
| 40 | 4 | `frameRateDenominator` | 1 |
| 44 | 4 | `writerProcessId` | PID de l'application |
| 48 | 4 | `writerGeneration` | +1 à chaque démarrage de l'application |
| 52 | 4 | réservé | 0 |
| 56 | 8 | `writerHeartbeatQpc` | QPC du dernier tour de boucle ; 0 = aucun |
| 64 | 8 | `qpcFrequency` | `QueryPerformanceFrequency` |
| 72 | 8 | `latestSequence` | 0 = aucune image ; n ≥ 1 sinon |
| 80 | 4 | `readerOverflow` | 1 si un filtre n'a pas trouvé de case libre |
| 84 | 44 | réservé | 0 |
| 128 + 64·k | 64 | `slot[k]`, k = 0..2 | +0 `seqlock` (u64), +8 `sequence` (u64), +16 `timestampQpc` (i64), +24 `contentKind` (u32), reste réservé |
| 512 + 64·r | 64 | `reader[r]`, r = 0..15 | +0 `processId` (u32), +4 `instanceId` (u32), +8 `lastReadQpc` (i64), +16 `filterProtocolMajor` (u16), +18 `filterProtocolMinor` (u16), +20 `status` (u32 : 0 OK, 1 version incompatible, 2 en-tête invalide), +24 `filterVersion` (u32), reste réservé |
| 1536 | 2 560 | réservé | 0 |
| 4096 + 1 382 400·k | 1 382 400 | `frame[k]` | plan Y 1280×720, puis plan UV entrelacé 1280×360 |

*   **`contentKind`** : 0 Neutre, 1 Écran, 2 Caméra, 3 Image, 4 Indisponible.
*   **Écriture** (un seul fil écrivain) : la séquence suivante est
    n = `latestSequence` + 1, écrite dans le tampon k = n mod 3, qui n'est
    jamais le dernier publié. Étapes : `seqlock[k]` += 1 (impair,
    `Interlocked.Increment`) ; écriture des pixels ; `sequence`,
    `timestampQpc`, `contentKind` ; `seqlock[k]` += 1 (pair,
    `Interlocked.Increment`, barrière complète) ;
    `Interlocked.Exchange(latestSequence, n)`. Le battement
    `writerHeartbeatQpc` est écrit à chaque tour de boucle. Aucun verrou n'est
    partagé entre processus : un processus qui plante ne bloque jamais l'autre.
*   **Lecture** : n = lecture acquise de `latestSequence`. Si n = 0, image
    neutre. Sinon k = n mod 3 ; s1 = `seqlock[k]` (lecture acquise) ; si s1 est
    impair, nouvel essai ; copie ; barrière de lecture ; s2 = `seqlock[k]`. La
    copie est valide si s1 = s2 et `sequence[k]` = n. Au plus 2 essais ; sinon
    le filtre renvoie la dernière copie valide qu'il garde, si elle respecte la
    règle d'image récente, sinon l'image neutre.
*   **Image récente (filtre)** : `writerHeartbeatQpc` non nul et de moins de
    **500 ms**. Sinon, ou si l'en-tête est absent, invalide ou d'une version
    majeure inconnue, le filtre sert son image neutre intégrée.
*   **Ouverture par le filtre** : il essaie `FILE_MAP_READ | FILE_MAP_WRITE`,
    puis `FILE_MAP_READ` seul. En lecture seule, il ne réserve pas de case de
    lecteur et l'écrit dans son journal. Avant toute lecture, `VirtualQuery`
    doit indiquer une taille d'au moins `SMD_TOTAL_SIZE` et l'en-tête doit être
    valide.
*   **Lecteurs** : chaque instance du filtre réserve une case par comparaison
    atomique sur `processId` (0 = libre) et y écrit un `instanceId` propre au
    processus. Le lecteur est identifié par la paire (`processId`,
    `instanceId`) et met à jour `lastReadQpc` à chaque image. Il est actif si
    `lastReadQpc` a moins de 2 s ; une case abandonnée par un processus planté
    expire seule. Table pleine : le filtre lit sans case, écrit
    `readerOverflow = 1` et l'événement dans son journal ; l'application
    affiche alors « nombre de lecteurs inconnu ». Le filtre sans case retente
    une réservation chaque seconde et remet l'indicateur à 1 à chaque échec ;
    l'application le lit et l'efface une fois par seconde, et le considère
    actif pendant 3 s après l'avoir vu. Il retombe donc seul quand une case se
    libère. Un filtre libère sa case à l'arrêt du flux (et à sa destruction).
    Un filtre d'une version majeure incompatible réserve quand même sa case et
    la tient à jour, pour rester visible dans l'écran « État ».
*   **Versions** : les 16 premiers octets (`magic` à `totalSize`) ne changeront
    jamais. Un changement de `protocolMajor` casse la compatibilité : le filtre
    sert l'image neutre, écrit `status = 1` dans sa case s'il peut en réserver
    une, et l'écart dans son journal ; l'écran « État » dit alors quel
    processus garde une ancienne version de la caméra. Un changement de
    `protocolMinor` n'ajoute que des champs dans les zones réservées ; les deux
    côtés ignorent ce qu'ils ne connaissent pas. Le filtre, rarement modifié,
    et l'application, mise à jour plus souvent, restent compatibles dans les
    deux sens.

### Le filtre caméra (fork de Softcam)

*   **Identité fixe** : nom affiché « ShareMyDesktop », CLSID constant défini
    une fois pour toutes. Teams mémorise la caméra par son nom ; ni l'un ni
    l'autre ne change d'une version à l'autre.
*   **Formats proposés** : trois types de média, tous en 1280×720 à 24 i/s :
    NV12 (format de l'anneau, copié tel quel), puis YUY2 et I420, convertis
    dans le filtre depuis l'image NV12 (tampon intermédiaire réservé au
    démarrage du flux). Le type choisi par l'hôte via
    `IAMStreamConfig::SetFormat` est proposé en premier à la connexion. La
    négociation RGB24 de Softcam est remplacée. Quelle que soit la source, le
    format négocié ne change jamais pendant le flux. La cadence demandée par
    l'hôte n'est pas vérifiée (les hôtes arrondissent 1/24 s) : le filtre
    garde 24 i/s. Plan B du jalon 1, appliqué : Chrome n'acceptait pas le NV12
    seul.
*   **Horloge** : `FillBuffer` attend l'échéance suivante,
    n × 416 667 unités de 100 ns depuis le démarrage du flux, sur l'horloge QPC
    avec une minuterie haute résolution
    (`CREATE_WAITABLE_TIMER_HIGH_RESOLUTION`, précision ~0,5 ms, sans
    modifier la résolution globale de Windows ; repli `Sleep`). L'horloge de
    référence du graphe n'est pas utilisée : certains hôtes n'en fournissent
    pas. Une échéance manquée n'est pas rattrapée. Le filtre
    horodate lui-même chaque image et répète la dernière image valide si
    l'application n'en a pas publié de nouvelle entre-temps, tant qu'elle
    respecte la règle d'image récente.
*   **Image neutre intégrée** : une image NV12 1280×720 compilée dans la DLL
    (logo et texte « ShareMyDesktop — diffusion en pause »). C'est la même
    image que l'application utilise comme source « Image » par défaut.
*   **Journal** : un fichier par processus hôte dans
    `%LOCALAPPDATA%\ShareMyDesktop\logs\camera-<exe>-<pid>.log`, limité
    en taille (1 Mo, puis rotation). Il note le chargement, la négociation du
    format, l'ouverture de la mémoire partagée, les passages à l'image neutre et
    leur cause. Il n'écrit jamais à chaque image. Un message identique n'est
    écrit qu'une fois par minute, sauf les changements d'état (image réelle ↔
    image neutre), jamais écartés. Chaque ligne porte l'heure locale et l'heure
    QPC en millisecondes, commune à tous les processus, pour mesurer les délais
    du plan de vérification.
*   **Prudence dans le processus de Teams** : pas d'exception C++ qui sort du
    filtre, pas d'allocation à chaque image (tampons réservés à la connexion),
    aucune dépendance autre que Windows et la bibliothèque standard C++.

### L'application C#

*   **Projets** : une bibliothèque `ShareMyDesktop.Core` sans interface (machine
    à états, sources, pipeline, écriture dans l'anneau, journal, diagnostic) et
    une application WPF `ShareMyDesktop.App` qui ne fait qu'afficher et
    transmettre des commandes. La bibliothèque se teste sans interface et, pour
    la machine à états, sans caméra ni GPU.
*   **Cible** : `net10.0-windows10.0.19041.0`, version minimale de Windows
    10.0.18362 (1903), publication autonome x64. Les API absentes de 1903
    (par exemple le réglage du pointeur, ajouté en 2004) sont gardées par
    `OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041)`, que l'analyseur
    CA1416 reconnaît.
*   **Machine à états (`BroadcastController`)** : l'application démarre
    toujours en `Neutral`. Les états sont `Neutral`, `Screen(m, démarrage)`,
    `Screen(m, diffusion)`, `Camera(démarrage)`, `Camera`, `Image(f)` et
    `Unavailable(raison)`. Les raisons sont `SessionLocked`, `SecureDesktop`,
    `Suspended` (raisons « de session »), et `MonitorLost`, `CaptureStalled`,
    `GpuDeviceLost`, `CameraLost`, `CameraBusy`, `CameraAccessDenied`. La
    table suivante fait foi ; toute combinaison absente laisse l'état inchangé
    et est notée dans le journal.

| État courant | Événement | État suivant | Source active | Image publiée |
| --- | --- | --- | --- | --- |
| tout état | `Stop` | `Neutral` | aucune | neutre, publiée avant l'arrêt de la source |
| tout état sauf `Unavailable(session)` | `SessionLocked`, `SecureDesktopEntered`, `Suspended` | `Unavailable(SessionLocked / SecureDesktop / Suspended)` | aucune | neutre |
| `Unavailable(session)` | `SessionUnlocked`, `SecureDesktopLeft`, `Resumed` | `Neutral` (pas de reprise de l'écran) | aucune | neutre |
| `Unavailable(session)` | `Select*` | inchangé (ignoré) | aucune | neutre |
| tout état sauf `Unavailable(session)` | `SelectScreen(m)` | `Screen(m, démarrage)` | ancienne source arrêtée, puis écran m | neutre jusqu'à la première image |
| `Screen(m, démarrage)` | `SourceStarted` (première image reçue) | `Screen(m, diffusion)` | écran m | écran |
| tout état sauf `Unavailable(session)` | `SelectCamera` | `Camera(démarrage)`, puis `Camera` à la première image | webcam | neutre jusqu'à la première image |
| tout état sauf `Unavailable(session)` | `SelectImage(f)` | `Image(f)`, ou `Neutral` avec un message si le fichier est illisible | aucune | image choisie |
| `Screen(*)` | `SourceFailed(MonitorLost)` | `Unavailable(MonitorLost)` | aucune | neutre |
| `Screen(*)` | `SourceStalled` | `Unavailable(CaptureStalled)` | aucune | « source indisponible » |
| `Screen(*)`, `Camera*` | `SourceFailed(GpuDeviceLost)` | `Unavailable(GpuDeviceLost)` | aucune | « source indisponible » |
| `Camera*` | `SourceFailed(CameraLost / CameraBusy / CameraAccessDenied)` | `Unavailable(raison)` | aucune | « source indisponible » |
| `Screen(m, diffusion)` | `ReadersLost` | `Neutral` | aucune | neutre |
| `Unavailable(autre)` | — | aucun retour automatique : sortie par `Select*` ou `Stop` | aucune | inchangée |

*   **Règle des lecteurs** : `ReadersLost` est émis en `Screen(m, diffusion)`
    quand on passe d'au moins un lecteur actif à zéro pendant **5 s de
    suite** (délai qui couvre Teams qui rouvre la caméra ou met la vidéo en
    pause). Choisir l'écran sans aucun lecteur est permis : la règle ne joue
    qu'après qu'au moins un lecteur a été vu. Jamais émis si `readerOverflow`
    vaut 1.
*   **Raison affichée** : dans tous les cas, la raison n'est affichée que dans
    l'application (icône, notification Windows, écran « État »), jamais dans
    le flux.
*   **Indicateur** : `IsScreenBroadcasting` n'est vrai qu'en
    `Screen(m, diffusion)`.
*   **Fil des événements** : les événements sont traités par un seul fil
    (file d'attente), sauf `Stop`, qui la contourne (voir « Raccourci
    global »).
*   **Sources (`IFrameSource`)** : chacune livre une texture GPU BGRA, ou rien.
    *   `ScreenSource` : Windows.Graphics.Capture sur un moniteur entier
        (`CreateForMonitor`), pool d'images libre de thread, 2 tampons, pointeur
        visible, bordure jaune laissée active. Windows ne livre une image que
        si l'écran change : un écran immobile ne coûte presque rien. Dans le
        gestionnaire `FrameArrived`, la texture capturée est copiée
        (`CopyResource`) dans une texture propre au pipeline, puis l'image
        Windows.Graphics.Capture est libérée tout de suite.
    *   `CameraSource` : MediaCapture en mode partagé en lecture
        (`SharedReadOnly`), ouvert seulement quand la source est active et
        fermé à la bascule. La caméra « ShareMyDesktop » est exclue de la liste
        des webcams (sinon le flux se filmerait lui-même). L'image reçue
        (MJPEG, YUY2 ou NV12 selon la webcam) est convertie en BGRA par
        MediaFrameReader puis envoyée au GPU.
        Implémenté autrement (17/12/2026) : MediaFrameReader livre du NV12
        déjà à la taille du rectangle de destination (rapport d'aspect
        conservé, redimensionnement par Windows) ; l'application copie
        l'image au centre de la sortie 1280×720 (`Nv12Letterbox`, repli au
        plus proche voisin si la taille diffère). La conversion BGRA et la
        mise à l'échelle sur le processeur coûtaient ~47 ms par image en
        1080p (16 i/s) ; c'est maintenant ~1–2 ms. Avec plusieurs webcams,
        « Ma caméra » ouvre un sous-menu ; le choix est retenu dans les
        réglages (`cameraDeviceId`).
    *   `ImageSource` : l'image choisie (taille limitée à l'import) est
        décodée une fois par `Windows.Graphics.Imaging.BitmapDecoder`, mise à
        l'échelle par `BitmapTransform` sur le processeur, convertie par
        `Nv12Converter` ; le résultat NV12 est gardé en cache. Le GPU n'est pas
        utilisé.
*   **Pipeline** : une boucle à 24 i/s prend la dernière texture de la source
    active :
    1.  `GpuScaler` réduit l'image en 1280×720 BGRA avec le processeur vidéo
        Direct3D 11 (meilleure qualité qu'un simple rééchantillonnage pour
        réduire un écran 4K), avec bandes noires pour garder le rapport
        d'aspect, jamais de rognage. Si le processeur vidéo refuse le format
        (`CheckVideoProcessorFormat`), repli sur le rendu d'un quadrilatère
        avec un échantillonneur linéaire sur une chaîne de mipmaps, noté dans
        le journal ;
    2.  copie vers une texture de lecture (3,7 Mo) ;
    3.  `Nv12Converter` convertit en NV12 (BT.709, plage limitée) avec les
        instructions vectorielles de .NET, ligne par ligne selon le `RowPitch`
        renvoyé par `Map` (jamais 1280 × 4), directement dans le tampon de
        l'anneau ;
    4.  `FrameRingWriter` publie l'image.
    À chaque tour, la boucle écrit le battement. Si la source ne livre rien de
    nouveau, elle republie la dernière image convertie sans repasser par le
    GPU. En cas d'échec de capture, elle publie l'image statique de l'état
    (neutre ou « source indisponible », selon la table), jamais l'ancienne
    image de l'écran. La perte du périphérique Direct3D (mise à jour de
    pilote, changement de carte) est traitée en recréant l'appareil et la
    source ; la machine à états passe en `Unavailable(GpuDeviceLost)` pendant
    ce temps.
*   **Fils et Direct3D 11** : un seul fil, celui de la boucle, utilise le
    contexte immédiat. Le gestionnaire `FrameArrived` ne fait que la copie de
    texture, protégée par `ID3D10Multithread::SetMultithreadProtected(true)`.
    L'adaptateur est celui qui affiche le moniteur capturé (l'`IDXGIOutput`
    qui correspond au `HMONITOR`), sinon l'adaptateur par défaut.
*   **Verrou de l'écrivain** : la publication d'une image de source et le
    `Stop` prennent le même verrou. La boucle vérifie l'état sous ce verrou
    avant de publier : aucune image d'écran ne peut suivre un `Stop`.
*   **Accès Direct3D depuis C#** : bibliothèque Vortice.Windows (MIT).
*   **Interface WPF** :
    *   icône de notification par H.NotifyIcon.Wpf (MIT), dont l'aspect suit
        l'état (neutre, écran diffusé, caméra, image, indisponible) ;
    *   un seul menu : « Ma caméra », « Mon écran ▸ moniteur 1…n », « Image ▸
        neutre / choisir… », « Arrêter », « État… », « Réglages… »,
        « Quitter » ;
    *   aperçu : une petite fenêtre qui affiche l'image publiée dans l'anneau
        (ce que voient les autres), lue par `FrameRingInspector` 5 fois par
        seconde et convertie en BGRA à demi-résolution (640×360) ;
        implémenté à 24 i/s (17/12/2026), car 5 i/s paraissait saccadé :
        vérification à chaque rendu WPF, conversion seulement quand une
        nouvelle image a été publiée ;
    *   écran « État » : source active, images par seconde réelles, nombre de
        lecteurs (ou « inconnu »), dernière erreur, version du protocole lue
        dans l'en-tête, statut de chaque filtre lecteur (dont « ancienne
        version de la caméra chargée dans <processus> : fermez-le puis
        rouvrez-le »), bouton « Exporter le diagnostic » ; interrogé une fois
        par seconde ;
    *   au premier lancement : conseil d'épingler l'icône dans la barre des
        tâches (Windows 11 la range sinon dans le menu de débordement), avec un
        lien vers les paramètres de la barre des tâches ; implémenté : un
        clic sur la notification ouvre `ms-settings:taskbar`, et les
        réglages ont un bouton vers la même page ;
    *   conseil affiché à la première diffusion de l'écran, et quand l'écran
        diffusé est le seul moniteur : mettre Teams sur un autre écran pour
        éviter la réunion imbriquée dans le flux ;
    *   messages d'erreur en français : ce qui s'est passé, ce que voient les
        autres, quoi faire (une ligne par raison dans `Strings.resx`).
*   **Raccourci global** : `RegisterHotKey` (par défaut Ctrl+Alt+Maj+S,
    réglable), reçu par une fenêtre de messages sur un fil dédié, qui n'est pas
    celui de l'interface. `Stop` contourne la file d'événements : sous le
    verrou de l'écrivain, il passe l'état à `Neutral`, efface la « dernière
    image convertie » et publie l'image neutre, puis demande l'arrêt de la
    source. Si la combinaison est déjà prise, l'application le dit et propose
    d'en choisir une autre.
*   **Démarrage** : pas de démarrage automatique ; l'utilisateur lance
    l'application depuis le menu Démarrer. Une seule instance par session
    (mutex nommé `Local\ShareMyDesktop.App`) ; un second lancement ouvre le
    menu de l'instance existante.
*   **Réglages** : `%LOCALAPPDATA%\ShareMyDesktop\settings.json`, avec un numéro
    de version. Fichier corrompu ou moniteur mémorisé disparu : retour aux
    valeurs par défaut, noté dans le journal. Les réglages ne mémorisent jamais
    la source active.
*   **Journal de l'application** : fichiers dans
    `%LOCALAPPDATA%\ShareMyDesktop\logs\`, 5 Mo par fichier, 5 fichiers
    gardés, écrits par `Serilog.Extensions.Logging.File` branché sur
    `Microsoft.Extensions.Logging`.
*   **Export du diagnostic** : une archive ZIP dans
    `%LOCALAPPDATA%\ShareMyDesktop\diagnostics\`, puis ouverture de
    l'Explorateur sur le fichier (le Bureau peut être redirigé vers OneDrive).
    Elle contient les versions (application, filtre, protocole), le build de
    Windows, les moniteurs, les caméras vues par DirectShow, la présence de
    l'enregistrement du filtre dans le registre, l'état de l'en-tête et de la
    table des lecteurs, les réglages et les journaux. Le chemin de l'image
    choisie est réduit à son nom de fichier ; les noms de machine et
    d'utilisateur sont remplacés par `<machine>` et `<user>`. Aucune capture
    d'écran, rien d'envoyé sur le réseau.

### Détection des ruptures

*   **Image récente (filtre)** : `writerHeartbeatQpc` non nul et de moins de
    500 ms (voir le Contrat).
*   **Source vivante (application)** : en état `Screen`, une image
    Windows.Graphics.Capture a été reçue depuis le dernier mouvement du
    pointeur sur le moniteur capturé, ou il y a moins de 1 s. Le pointeur est
    lu à chaque tour de boucle (`GetCursorPos`). Comme le pointeur est capturé,
    son mouvement produit normalement une nouvelle image ; son absence signale
    une capture bloquée.

| Rupture | Signal | Événement | Test d'acceptation |
| --- | --- | --- | --- |
| Verrouillage | `WTS_SESSION_LOCK` / `WTS_SESSION_UNLOCK` (`WTSRegisterSessionNotification`) | `SessionLocked` / `SessionUnlocked` | Win+L pendant la diffusion |
| Déconnexion de la console | `WTS_CONSOLE_DISCONNECT`, `WTS_REMOTE_CONNECT` | `SessionLocked` | changement rapide d'utilisateur |
| Invite UAC | `EVENT_SYSTEM_DESKTOPSWITCH` (`SetWinEventHook`), puis `OpenInputDesktop` et `GetUserObjectInformation(UOI_NAME)` : nom différent de « Default », ou échec d'ouverture | `SecureDesktopEntered` / `SecureDesktopLeft` | lancer un programme en administrateur |
| Moniteur perdu ou résolution changée | `GraphicsCaptureItem.Closed` ; `WM_DISPLAYCHANGE` suivi d'une vérification que le moniteur existe toujours | `SourceFailed(MonitorLost)` | Win+P « Second écran uniquement » ; câble débranché |
| DWM ou GPU | `DXGI_ERROR_DEVICE_REMOVED` / `DXGI_ERROR_DEVICE_RESET` sur un appel D3D ; exception du pool d'images | `SourceFailed(GpuDeviceLost)` | carte graphique désactivée puis réactivée dans le Gestionnaire de périphériques |
| Veille | `WM_POWERBROADCAST` : `PBT_APMSUSPEND` / `PBT_APMRESUMEAUTOMATIC` | `Suspended` / `Resumed` | mise en veille pendant la diffusion |
| Capture bloquée sans signal | pointeur déplacé sur le moniteur capturé et aucune image depuis 1 s | `SourceStalled` | `FramePipelineTests` (horloge et source factices) |

Risque restant : une capture bloquée sans aucun de ces signaux et sans
mouvement du pointeur continue de montrer la dernière image, déjà diffusée
légitimement (voir « Risks & Mitigations »).

Compléments de l'implémentation (17/12/2026) :

*   **Verrouillage ou UAC** : l'écran de verrouillage et l'invite UAC sont
    tous deux le bureau « Winlogon ». Quand la sonde du bureau d'entrée voit
    un bureau sécurisé, elle interroge l'état de la session
    (`WTSQuerySessionInformation(WTSSessionInfoEx)`) : session verrouillée →
    `SessionLocked`, sinon `SecureDesktopEntered`. La raison affichée reste
    juste même si la sonde passe avant `WTS_SESSION_LOCK`.
*   **Démarrage sans image** : une source sélectionnée qui ne livre aucune
    image en 5 s émet `SourceFailed` : `CameraBusy` pour la webcam (par
    exemple tenue par une autre application), `CaptureStalled` pour l'écran.
*   **Échecs de capture d'écran** : `GpuDeviceLost` est réservé à
    `DXGI_ERROR_DEVICE_REMOVED` / `DXGI_ERROR_DEVICE_RESET` ; toute autre
    erreur de capture, au démarrage ou pendant la diffusion, donne
    `CaptureStalled`. Après `GpuDeviceLost` en diffusion d'écran, l'appareil et
    la capture du même moniteur sont recréés au bout de 2 s, au plus 3 fois de
    suite, si l'état n'a pas changé entre-temps (Stop, autre sélection,
    verrouillage).
*   **Mesure du CUJ 1** : le journal de l'application note le délai entre la
    sélection et la première image de la source.

### Installation

*   **Format** : un MSI (WiX v5), installé pour toute la machine, x64, dans
    `C:\Program Files\ShareMyDesktop\`. MSIX est écarté : il ne permet pas
    d'enregistrer un filtre DirectShow visible par les autres applications.
*   **Conditions** : Windows x64, build 18362 ou plus.
*   **Emplacements** : application dans `C:\Program Files\ShareMyDesktop\`,
    filtre dans `C:\Program Files\ShareMyDesktop\camera\`.
*   **Enregistrement du filtre** : action personnalisée différée et élevée qui
    lance `regsvr32.exe /s` sur le filtre, donc son `DllRegisterServer`
    (enregistrement COM et inscription dans la catégorie des périphériques
    d'entrée vidéo) ; `regsvr32.exe /u /s` (`DllUnregisterServer`) à la
    désinstallation et en cas d'annulation.
*   **Fichiers verrouillés** : tant que Teams lit la caméra, la DLL du filtre
    est chargée dans Teams. L'installateur utilise le gestionnaire de
    redémarrage de Windows pour proposer de fermer Teams ; sinon le
    remplacement se fait au prochain redémarrage.
*   **Signature** : l'application, le filtre et le MSI sont signés (certificat
    en question ouverte).
*   **Désinstallation** : désenregistrement du filtre (aucune caméra fantôme
    dans Teams), suppression des fichiers du programme. Les réglages et
    journaux de `%LOCALAPPDATA%` restent (on ne touche pas aux profils des
    utilisateurs depuis un MSI machine).

### Budget de ressources

*   Mémoire partagée : en-tête plus 3 × 1,4 Mo.
*   Budget provisoire (G9) : au plus 10 % du processeur total et 20 % du
    moteur GPU 3D ou vidéo (Gestionnaire des tâches, moyenne sur 60 s), avec
    un écran 4K animé à 24 i/s sur le portable le plus modeste. Il est
    confirmé au jalon 2 : écran 4K et 1080p diffusé à 24 i/s, écran immobile
    et écran animé, avec et sans Teams en réunion.
*   Règle de décision au jalon 2 : si le budget est dépassé, passer à 20 i/s
    et mesurer à nouveau ; s'il l'est encore, passer à la conversion NV12 sur
    le GPU (alternative N) et mesurer à nouveau ; s'il l'est toujours, arrêter
    et réviser la conception.

## Alternatives Considered

Les alternatives A à K viennent de l'idéation
([`concepts_brief.md`](../../concepts_brief.md), « le brief »). Les
alternatives L à S ont été examinées pendant la rédaction de ce document et sa
revue.

### Alternative A : OBS Studio et sa caméra virtuelle, même préconfiguré

*   **Pros** : existe, gratuit, observé en fonctionnement sur les postes de
    l'entreprise ; aucune ligne de code à écrire.
*   **Cons** : installation et configuration (scènes, sources) trop compliquées
    pour des collègues non spécialistes. Même préconfiguré, changer d'écran
    demande de modifier les propriétés de la source de capture dans OBS, ce
    qu'un utilisateur ordinaire ne sait pas faire en réunion (ShareMyDesktop :
    un clic dans un menu). OBS ne couvre pas non plus le reste du besoin : image
    neutre imposée au niveau de la caméra quand l'application est arrêtée,
    repli au verrouillage et à l'UAC, export de diagnostic.
*   **Reason for Rejection** : Rejected by author: trop compliqué à installer
    et à configurer pour les collègues, même en version portable préconfigurée,
    en particulier pour changer d'écran.
    Son **concept** (filtre DirectShow alimenté par mémoire partagée) est en
    revanche repris.

### Alternative B : ManyCam, XSplit VCam

*   **Pros** : produits finis qui font la même chose.
*   **Cons** : licences payantes par poste ; pas de maîtrise des règles de
    confidentialité.
*   **Reason for Rejection** : Rejected by author: non évalués, pour des raisons
    de licence.

### Alternative C : caméra virtuelle Media Foundation comme voie unique (choix initial du brief)

*   **Pros** : API officielle de Windows 11 ; le composant tourne dans le
    Frame Server, hors du processus de Teams, donc un défaut du composant ne
    fait pas planter Teams ; vue aussi par les applications qui n'utilisent
    que Media Foundation.
*   **Cons** : non prototypée ; Windows 11 seulement ; la mémoire partagée doit
    être lisible par le compte du service Frame Server ; si Teams ne la voit
    pas, il faut tout refaire en DirectShow.
*   **Reason for Rejection** : Rejected by author: le test sur les postes de
    l'entreprise a été fait avec une caméra DirectShow (OBS), pas avec Media
    Foundation ; DirectShow y a été observé en fonctionnement et couvre aussi
    Windows 10. Media
    Foundation est reporté à une version ultérieure, branché sur le même
    contrat en mémoire partagée.

### Alternative D : Windows 11 seul en version 1

*   **Pros** : une seule configuration à tester ; support standard de
    Windows 10 terminé le 14 octobre 2025.
*   **Cons** : exclut les postes Windows 10 encore présents.
*   **Reason for Rejection** : Rejected by author: avec un filtre DirectShow, le
    même composant fonctionne sous Windows 10 ; Windows 10 (build 1903 ou plus)
    entre dans la version 1, au prix d'une seconde configuration de test.

### Alternative E : supprimer le relais de la vraie webcam

*   **Pros** : moins de code, pas de gestion des formats de webcam ni de
    partage de la webcam ; Teams sait déjà changer de caméra.
*   **Cons** : pour passer du visage à l'écran, l'utilisateur doit changer de
    caméra dans les réglages de Teams, en pleine réunion.
*   **Reason for Rejection** : Rejected by author: l'utilisateur doit pouvoir
    passer de la webcam à l'écran depuis ShareMyDesktop sans toucher à Teams.

### Alternative F : cadre de rappel dessiné par l'application

*   **Pros** : apparence réglable (couleur, épaisseur), visible aussi en plein
    écran si la fenêtre est au premier plan.
*   **Cons** : fenêtre transparente à exclure de la capture, à garder au
    premier plan sur le bon moniteur ; code supplémentaire.
*   **Reason for Rejection** : Rejected by author: la bordure jaune native de
    Windows.Graphics.Capture remplit ce rôle sans code, et disparaît d'elle-même
    quand la capture s'arrête.

### Alternative G : effet miroir dans l'application

*   **Pros** : aucun.
*   **Cons** : Teams ne retourne que l'aperçu local ; le flux envoyé est déjà à
    l'endroit. Retourner l'image inverserait le texte pour les autres.
*   **Reason for Rejection** : Rejected by author: on désactive plutôt « Mettre
    ma vidéo en miroir » dans Teams.

### Alternative H : pilote noyau (AVStream)

*   **Pros** : vu par toutes les applications comme une vraie webcam.
*   **Cons** : signature de pilote Microsoft, code noyau, risque d'écran bleu.
*   **Reason for Rejection** : Rejected by author: coût et risque sans rapport
    avec le besoin.

### Alternative I : caméra virtuelle entièrement en C# (composant COM managé)

*   **Pros** : un seul langage.
*   **Cons** : le runtime .NET serait chargé dans le processus de Teams ou du
    navigateur, avec des conflits de version possibles ; ce n'est pas pris en
    charge par Microsoft.
*   **Reason for Rejection** : Rejected by author: fragile et non pris en
    charge ; on garde un composant natif minimal.

### Alternative J : capture GDI (BitBlt)

*   **Pros** : disponible partout, simple.
*   **Cons** : copie tout l'écran sur le processeur à chaque image, même
    immobile ; coûteux en 1080p et plus.
*   **Reason for Rejection** : Rejected by author: trop coûteux ;
    Windows.Graphics.Capture ne livre une image que si l'écran change et dessine
    la bordure de rappel.

### Alternative K : partage natif de Teams, « Prendre le contrôle », Assistance rapide ; capture d'une fenêtre ou d'une zone

*   **Pros** : déjà disponibles (partage natif) ; une fenêtre ou une zone
    montrerait moins de données sensibles.
*   **Cons** : un seul écran visible à la fois ; la capture de fenêtre ou de
    zone ajoute une interface de sélection.
*   **Reason for Rejection** : Rejected by author: le besoin est la
    simultanéité ; un moniteur entier suffit en version 1. La capture d'une
    fenêtre est prévue en version 2.

### Alternative L : Softcam utilisé tel quel

*   **Pros** : presque aucun code natif ; bibliothèque MIT, utilisable avec
    Teams selon son projet (non vérifié).
*   **Cons** : le contrat est celui de Softcam : pas d'image neutre propre au
    filtre sous notre contrôle, pas de version de protocole, pas de comptage
    des lecteurs, pas de journal ; format RGB24.
*   **Reason for Rejection** : Rejected by author: les objectifs G3 (sûr par
    défaut) et G7 (diagnostic) dépendraient d'une bibliothèque tierce ; on
    forke Softcam et on remplace son protocole.

### Alternative M : filtre écrit à partir des DirectShow BaseClasses

*   **Pros** : contrôle total, aucun code tiers hors Microsoft.
*   **Cons** : 1 000 à 1 500 lignes de C++ à écrire ; les pièges de DirectShow
    avec Teams (formats refusés, horodatage, enregistrement) restent à
    découvrir sans référence fonctionnelle.
*   **Reason for Rejection** : Rejected by author: le fork de Softcam part d'un
    filtre utilisé avec Teams selon son projet (non vérifié, à confirmer au
    jalon 1). Cette alternative est le plan B si Softcam ne convient pas.

### Alternative N : tout le traitement d'image sur le GPU (sortie NV12)

*   **Pros** : charge processeur minimale, même en 4K.
*   **Cons** : plus de code Direct3D ; comportement variable selon le pilote
    graphique, surtout sur des GPU Intel anciens.
*   **Reason for Rejection** : Rejected by author: la mise à l'échelle sur le
    GPU suffit à supprimer la relecture coûteuse ; la conversion NV12 sur le
    GPU reste le levier de repli si la mesure sur le portable le plus modeste
    dépasse le budget.

### Alternative O : tout le traitement d'image sur le processeur

*   **Pros** : code simple, testable sans carte graphique, peu dépendant du
    pilote.
*   **Cons** : en 4K à 24 i/s, environ 800 Mo/s relus depuis le GPU et mis à
    l'échelle sur le processeur, en même temps que Teams encode la vidéo.
*   **Reason for Rejection** : Rejected by author: risque de dépasser le budget
    processeur sur un portable modeste.

### Alternative P : interface WinForms

*   **Pros** : icône de notification native, moins de dépendances, démarrage
    plus léger.
*   **Cons** : gestion délicate des écrans haute densité ; mise en page plus
    difficile à faire évoluer.
*   **Reason for Rejection** : Rejected by author: WPF gère mieux les DPI et
    sépare mieux l'interface de la machine à états ; l'icône de notification
    passe par H.NotifyIcon.Wpf.

### Alternative Q : démarrage avec Windows (toujours, ou en option)

*   **Pros** : la caméra est prête dès l'ouverture de session ; moins de
    « pourquoi la caméra affiche-t-elle "en pause" ? ».
*   **Cons** : un processus de capture d'écran tourne sur tous les postes
    (démarrage toujours actif) ; entrée de registre par utilisateur à nettoyer
    à la désinstallation (option).
*   **Reason for Rejection** : Rejected by author: rien ne tourne à l'insu de
    l'utilisateur, ce qui facilite l'accord de l'informatique ; l'utilisateur
    lance l'application depuis le menu Démarrer.

### Alternative R : événement nommé signalé à chaque nouvelle image (brief)

*   **Pros** : le lecteur est prévenu dès qu'une image est publiée, sans
    attendre son prochain tour ; utile à un lecteur qui fonctionne « à la
    demande ».
*   **Cons** : un second objet nommé à créer et à sécuriser ; risque qu'un
    lecteur attende l'événement dans le fil de DirectShow et bloque Teams ;
    gain de délai d'au plus une image (42 ms à 24 i/s).
*   **Reason for Rejection** : Rejected by author: le filtre lit l'anneau à sa
    propre cadence, l'événement n'apporte au plus qu'une image de gain, et il
    ajoute un second objet nommé à sécuriser. À reprendre si un composant
    Media Foundation a besoin d'être prévenu à chaque image.

### Alternative S : capture par DXGI Desktop Duplication

*   **Pros** : disponible depuis Windows 8 ; livre les zones modifiées de
    l'écran.
*   **Cons** : pas de bordure de rappel ; le pointeur est à dessiner
    soi-même ; l'accès est perdu à chaque changement de mode d'affichage ou de
    bureau, et il faut le recréer.
*   **Reason for Rejection** : Rejected by author: Windows.Graphics.Capture
    fournit la bordure de rappel et le pointeur sans code supplémentaire.

--------------------------------------------------------------------------------

## Non-Functional Requirements

*   **Sécurité et confidentialité** : la diffusion de l'écran n'existe que tant
    que l'état `Screen` est actif et qu'une capture réelle tourne ; toute
    rupture mène à l'image neutre ou « source indisponible » (G3). La mémoire
    partagée est limitée à la session de l'utilisateur. Aucune donnée ne quitte
    le poste en dehors du flux vidéo que l'utilisateur envoie lui-même à Teams.
    Le diagnostic ne contient aucune image.
*   **Stabilité de Teams** : le filtre tourne dans le processus de Teams. Il ne
    laisse sortir aucune exception, n'alloue rien à chaque image et n'attend
    jamais l'application (pas de verrou partagé).
*   **Performance** : budget processeur et GPU fixé après mesure sur le
    portable le plus modeste (jalon 2 du plan d'implémentation).
*   **Déploiement et retour arrière** : le retour à une version précédente se
    fait en réinstallant le MSI précédent. Le protocole versionné permet
    qu'un filtre et une application de versions différentes fonctionnent
    ensemble tant que la version majeure est la même.

## Risks & Mitigations

| Risque | Probabilité | Impact | Mitigation | Critère d'arrêt |
| --- | --- | --- | --- | --- |
| Teams ou Chromium abandonnent DirectShow pour les caméras | faible à moyen terme | la caméra disparaît | composant Media Foundation sur le même contrat (Future Improvements) ; nouveau test de la matrice à chaque version majeure de Teams, Edge et Chrome | aucun hôte de la matrice ne voit plus la caméra |
| Hôte durci (sandbox) ou EDR qui bloque la DLL ou l'accès à la mémoire partagée | moyenne | pas de caméra sur certains postes | signature, accord de l'informatique, plans B du jalon 1 | l'informatique refuse la signature ou le composant |
| Notifications ou fenêtres surgissantes sur l'écran diffusé | élevée | fuite de contenu (aperçu d'un courriel) | conseil dans le guide : activer le mode Concentration de Windows pendant la diffusion ; risque accepté | — |
| Contenu HDR ou protégé (DRM) | moyenne | image délavée ou noire | documenté dans le guide ; risque accepté | — |
| Capture bloquée sans signal ni mouvement du pointeur | faible | la dernière image légitime continue d'être diffusée | détection des ruptures ; risque restant accepté | — |
| Mainteneur unique | élevée | plus de correctif si l'auteur part | protocole et conception documentés ; responsable et critère d'arrêt à nommer (Open Questions) | Teams propose le partage simultané natif |
| Limites dépassées (plus de 4 flux, plus de 16 lecteurs, source au-delà de 4K) | faible | lisibilité ou comptage des lecteurs non garantis | limites documentées : 4 flux visés, 16 lecteurs, sources jusqu'en 4K | — |

## Future Improvements

*   **Composant Media Foundation** : lire le même anneau depuis une caméra
    virtuelle Media Foundation (Windows 11), pour sortir le composant du
    processus de Teams et être vu par les applications Media Foundation.
*   **Conversion NV12 sur le GPU** : si la mesure de charge le demande.
*   **Capture d'une fenêtre** (prévue en version 2), par exemple avec le
    sélecteur natif `GraphicsCapturePicker`, qui montre moins de données qu'un
    moniteur entier ; capture d'une zone ensuite.
*   **Démarrage avec Windows en option**, si la friction du lancement manuel
    se confirme à l'usage.

## Additional Resources

*   [`concepts_brief.md`](../../concepts_brief.md) : brief d'idéation du
    2026-12-17 (« le brief » dans ce document).
*   Softcam : `https://github.com/tshino/softcam` (licence MIT), base du
    filtre.
*   Rapports de revue de ce dossier, dont
    [consolidated_review_report.md](consolidated_review_report.md) et
    [goldfish_review_report.md](goldfish_review_report.md).

--------------------------------------------------------------------------------

## Detailed Implementation Plan

Conventions : le code, les identifiants, les commentaires et les journaux sont
en anglais. L'interface et la documentation utilisateur sont en français. Tous
les chemins sont relatifs à la racine du dépôt.

### Ordre de réalisation (jalons)

1.  **Jalon 1 — Preuve de bout en bout.** Contrat (`smd_protocol.h` et copie
    C#), fork du filtre avec lecture de l'anneau, image neutre et journal,
    `Nv12Converter`, écriture d'une mire animée depuis une console C# de test,
    scripts d'enregistrement pour le développement. Critères go/no-go :
    *   la caméra « ShareMyDesktop » affiche la mire dans le nouveau Teams,
        dans Teams web sous Edge et Chrome, sous Windows 11 et Windows 10 22H2 ;
    *   le journal du filtre de chaque hôte indique « ring opened read-write » ;
    *   l'image neutre apparaît moins de 500 ms après l'arrêt de la console ;
    *   la console relancée pendant que Teams lit reprend la diffusion ;
    *   lisibilité à 4 flux selon le critère du plan de vérification ;
    *   la liste « fichier d'origine de Softcam → repris, modifié ou supprimé »
        et le commit épinglé sont inscrits dans `THIRD_PARTY_NOTICES.md` et
        dans ce document.

    Plans B si un critère échoue :

    | Échec au jalon 1 | Plan B |
    | --- | --- |
    | NV12 refusé par un hôte | le filtre propose en plus YUY2 et I420 1280×720, convertis dans le filtre (appliqué le 17/12/2026 : Chrome) |
    | Accès refusé à la mémoire partagée | niveau d'intégrité bas (SDDL `S:(ML;;NW;;;LW)`) après revue de sécurité ; sinon l'hôte concerné sort de la matrice |
    | Journal du filtre non inscriptible | le journal se désactive sans erreur ; l'état du filtre reste visible par `status` dans la table des lecteurs |
    | Softcam ne fonctionne pas avec Teams | écriture directe à partir des BaseClasses (Alternative M) |
    | Lisibilité insuffisante à 4 flux | limiter l'usage visé à 2 ou 3 flux et le documenter |

2.  **Jalon 2 — Mesure de charge.** `ScreenSource`, `GpuScaler` et
    `FramePipeline` branchés sur la console. Mesure sur le portable le plus
    modeste (protocole décrit dans le plan de vérification), puis règle de
    décision du Budget de ressources. Le budget G9 confirmé est inscrit dans
    ce document avant de continuer.
3.  **Jalon 3 — Machine à états et sources.** `BroadcastController`,
    `CameraSource`, `ImageSource`, `SessionWatcher`.
4.  **Jalon 4 — Interface WPF.** Icône, menu, raccourci, aperçu, « État »,
    réglages.
5.  **Jalon 5 — Diagnostic.** Journal de l'application, export, tests de
    diagnostic.
6.  **Jalon 6 — Installateur.** MSI signé, installation et désinstallation
    sur les deux versions de Windows, guide utilisateur.

**Fichiers par jalon** (numéros des items ci-dessous) :

| Jalon | Items |
| --- | --- |
| 1 | 1, 2, 2b, 3 à 7, 10, 13 à 24, 26 à 29, 39, 58, 61, 63, 64, 65, 66 à 69 |
| 2 | 32, 36, 37, 38, 41, 65b |
| 3 | 30, 31, 33, 34, 35, 40, 42, 43, 44, 62, 65c |
| 4 | 11, 12, 48 à 57, 70 |
| 5 | 46, 47, 65d |
| 6 | 8, 9, 59, 60 |

L'item 25 (`NeutralFrameGen`) n'est lancé qu'à la main, quand `neutral.png`
change ; il n'appartient à aucun jalon de build.

### Target Files to Create/Modify

Le dépôt ne contient aujourd'hui que la documentation : tous les fichiers de
code sont à créer.

#### Racine du dépôt

##### 1. `ShareMyDesktop.sln` (Create)

*   **Type / Scope** : solution Visual Studio (2022 ou plus récent, charges de
    travail « Développement Desktop C++ » et « .NET »).
*   **Proposed Changes** : regroupe tous les projets C# et C++ en plate-forme
    x64 uniquement, configurations Debug et Release. Construit par
    `msbuild ShareMyDesktop.sln -restore -p:Configuration=Release
    -p:Platform=x64` (le projet C++ ne se construit pas avec `dotnet build`).
    Les dépendances de projet imposent l'ordre : BaseClasses, puis
    `ShareMyDesktop.Camera.Core`, puis le filtre et les tests C++, puis les
    projets C#.

##### 2. `Directory.Build.props` (Create)

*   **Type / Scope** : configuration de build commune aux projets C#.
*   **Proposed Changes** : `Platform` x64, `Nullable` activé,
    `TreatWarningsAsErrors`, `AnalysisLevel` fixé à `10.0-recommended`,
    `ManagePackageVersionsCentrally` activé, numéro de version unique
    (`1.0.0`) repris par le filtre et le MSI.
    Implémenté (17/12/2026) : `SmdVersionMajor/Minor/Patch` définissent
    `Version` ; les réglages propres au C# ne s'appliquent qu'aux `.csproj`.
    Le projet du filtre passe ces numéros en macros `SMD_VERSION_*`
    (`Version.h`) à la ressource de version, à l'en-tête du journal et à
    `filterVersion` (0x00MMmmpp). Le MSI lit la même propriété `Version`.

##### 2b. `Directory.Packages.props` (Create)

*   **Type / Scope** : versions centralisées des paquets NuGet.
*   **Proposed Changes** : `Vortice.Direct3D11`, `Vortice.DXGI`,
    `H.NotifyIcon.Wpf`, `Serilog.Extensions.Logging.File`,
    `Microsoft.Extensions.Logging`, `xunit`, `xunit.runner.visualstudio`,
    `Microsoft.NET.Test.Sdk`, `coverlet.collector`. Les dernières versions
    stables sont épinglées au jalon 1 et ne changent que par une modification
    de ce fichier. Le paquet C++ `Microsoft.googletest.v140.windesktop.msvcstl.static.rt-static`
    est épinglé dans le `packages.config` du projet de tests C++.

##### 3. `global.json` (Create)

*   **Type / Scope** : version du SDK .NET.
*   **Proposed Changes** : fixe le SDK .NET 10 (bande de fonctionnalités
    actuelle, `rollForward: latestFeature`).
    Implémenté autrement (17/12/2026) : `10.0.100` comme minimum avec
    `rollForward: latestMajor`. Le poste de développement n'a que le SDK 11,
    qui construit la cible `net10.0` ; `latestFeature` aurait bloqué le
    build.

##### 4. `.editorconfig` (Create)

*   **Type / Scope** : style de code.
*   **Proposed Changes** : conventions C# (.NET) et C++ (indentation,
    encodage UTF-8, fins de ligne CRLF).

##### 5. `README.md` (Create)

*   **Type / Scope** : documentation développeur (anglais).
*   **Proposed Changes** : prérequis, construction, exécution des tests,
    structure du dépôt, lien vers `docs/protocol.md` et vers ce document de
    conception.

##### 6. `THIRD_PARTY_NOTICES.md` (Create)

*   **Type / Scope** : licences tierces.
*   **Proposed Changes** : texte de licence MIT et version de Softcam (version
    forkée, identifiant de commit et liste « fichier d'origine → repris,
    modifié ou supprimé »), Vortice.Windows, H.NotifyIcon.Wpf, Serilog
    (Apache-2.0), DirectShow BaseClasses (si incluses par Softcam, avec leur
    licence d'origine). Livré aussi dans le dossier d'installation.

#### Documentation

##### 7. `docs/protocol.md` (Create)

*   **Type / Scope** : spécification du contrat v1 (anglais).
*   **Proposed Changes** : recopie en anglais de la section « Contrat en
    mémoire partagée » de ce document (nom, sécurité, cycle de vie, table de
    disposition, algorithmes, seuils, versions). C'est la référence d'un futur
    composant Media Foundation.

##### 8. `docs/user-guide.md` (Create)

*   **Type / Scope** : guide utilisateur (français).
*   **Proposed Changes** : installation, choix de la caméra dans Teams,
    utilisation du menu et du raccourci, conseils (désactiver « Mettre ma vidéo
    en miroir », mettre Teams sur un autre écran que celui diffusé), sens de la
    bordure jaune, épingler l'icône dans la barre des tâches, activer le mode
    Concentration de Windows pendant la diffusion, limites (HDR, contenus
    protégés), que faire si la caméra n'apparaît pas ou affiche « en pause »,
    comment exporter et envoyer le diagnostic.

##### 9. `docs/designs/sharemydesktop.md` (Modify)

*   **Type / Scope** : ce document de conception.
*   **Proposed Changes** : déjà écrit ; mis à jour à la fin du jalon 1 (liste
    des fichiers de Softcam, résultats go/no-go) et du jalon 2 (budget G9
    confirmé).

#### Ressources graphiques

##### 10. `assets/neutral.png` (Create)

*   **Type / Scope** : image neutre, 1280×720.
*   **Proposed Changes** : fond uni sombre, logo, texte « ShareMyDesktop —
    diffusion en pause ». Source unique de l'image neutre de l'application et
    du filtre.

##### 11. `assets/unavailable.png` (Create)

*   **Type / Scope** : image « source indisponible », 1280×720.
*   **Proposed Changes** : texte « Source indisponible », sans raison. Les
    états qui l'utilisent sont ceux de la table état × événement (colonne
    « Image publiée »).

##### 12. `assets/icons/app.ico`, `tray-neutral.ico`, `tray-screen.ico`, `tray-camera.ico`, `tray-image.ico`, `tray-unavailable.ico` (Create)

*   **Type / Scope** : icônes (16, 20, 24, 32 px).
*   **Proposed Changes** : `tray-screen` se distingue nettement (point rouge)
    pour signaler la diffusion de l'écran.
    Implémenté autrement (17/12/2026) : un seul dessin vectoriel
    (`src/ShareMyDesktop.App/Resources/AppIconArt.cs` : tuile arrondie en
    dégradé, écran blanc portant l'objectif d'une caméra). `tools/IconGen`
    en tire `assets/icons/app.ico` (16 à 256 px), icône de l'exécutable et
    de toutes les fenêtres. La zone de notification utilise le même dessin,
    rendu à l'exécution en 16/24/32 px, avec une tuile colorée selon l'état :
    rouge (écran diffusé, visible même à 16 px), orange (démarrage), vert
    (webcam), bleu-violet (image), gris (pause), ambre avec pastille
    (indisponible).

#### Contrat partagé

##### 13. `src/protocol/smd_protocol.h` (Create)

*   **Type / Scope** : en-tête C du contrat v1.
*   **Proposed Changes** : reproduit la table de disposition de la section
    « Contrat en mémoire partagée » : constantes (dont `SMD_TOTAL_SIZE`,
    `SMD_STALE_MS = 500`, `SMD_READER_EXPIRY_MS = 2000`,
    `SMD_READERS_LOST_MS = 5000`, nom de l'objet), énumérations
    `SmdContentKind` et `SmdReaderStatus`, structures `SmdHeader`,
    `SmdSlotInfo`, `SmdReaderSlot`, et un `static_assert` sur chaque taille et
    chaque position.

#### Filtre caméra (fork de Softcam)

Les noms de fichiers d'origine sont ceux du dépôt Softcam (`tshino/softcam`)
au moment du fork ; l'identifiant de commit est noté dans
`THIRD_PARTY_NOTICES.md`.

##### 14. `src/ShareMyDesktop.Camera/ShareMyDesktop.Camera.vcxproj` (Create)

*   **Type / Scope** : projet C++ (DLL x64).
*   **Proposed Changes** : C++20, `/W4 /WX`, `/analyze` en Release, CRT
    statique (aucune dépendance à installer dans le processus de Teams),
    inclut `src/protocol/`, se lie à `ShareMyDesktop.Camera.Core` (item 67) et
    aux BaseClasses (item 15), génère `ShareMyDesktop.Camera.dll`. Aucun outil
    n'est appelé pendant le build : `neutral_nv12.bin` est lu depuis
    `assets/` (item 69).

##### 15. `src/ShareMyDesktop.Camera.BaseClasses/` (Create, copie de Softcam)

*   **Type / Scope** : bibliothèque statique C++ contenant les DirectShow
    BaseClasses incluses dans Softcam.
*   **Proposed Changes** : sources copiées sans modification, avec leur
    licence ; projet `ShareMyDesktop.Camera.BaseClasses.vcxproj` en `/W3`, sans
    `/WX` ni `/analyze` (code tiers non modifié).

##### 16. `src/ShareMyDesktop.Camera/DShowSoftcam.cpp` / `.h` (Create, copie modifiée de Softcam)

*   **Type / Scope** : filtre source DirectShow et sa broche de sortie.
*   **Proposed Changes** :
    *   un seul type de média proposé : `MEDIASUBTYPE_NV12`, 1280×720,
        `AvgTimePerFrame` = 1/24 s ; `GetMediaType` et `CheckMediaType`
        refusent tout le reste ; `IAMStreamConfig` renvoie ce seul format ;
    *   `FillBuffer` attend l'échéance suivante (voir « Horloge » dans le plan
        technique), demande l'image à `FrameRingReader` ; si elle n'est pas
        récente ou absente, copie `NeutralFrame` ; horodate l'échantillon ;
    *   suppression de tout appel à l'API d'émission de Softcam et de la
        conversion RGB24 ;
    *   aucune exception ne sort des méthodes COM (blocs `try`/`catch` qui
        renvoient `E_FAIL` et écrivent dans le journal).

##### 17. `src/ShareMyDesktop.Camera/softcam.cpp`, `softcam.h`, `FrameBuffer.cpp`, `FrameBuffer.h`, `Watchdog.cpp`, `Watchdog.h` (Delete après copie)

*   **Type / Scope** : API d'émission et protocole de Softcam.
*   **Proposed Changes** : non repris : remplacés par notre protocole
    (`FrameRingReader`) et par l'écriture C#. Ces noms viennent du dépôt
    Softcam et sont confirmés à l'import (liste du jalon 1).

##### 18. `src/ShareMyDesktop.Camera/CameraIds.h` (Create)

*   **Type / Scope** : identité du filtre.
*   **Proposed Changes** : CLSID constant (GUID généré une fois et jamais
    modifié), nom affiché `L"ShareMyDesktop"`. Commentaire qui interdit de les
    changer (Teams mémorise la caméra).

##### 19. `src/ShareMyDesktop.Camera.Core/FrameRingReader.cpp` / `.h` (Create)

*   **Type / Scope** : lecture de l'anneau (dans la bibliothèque statique de
    l'item 67).
*   **Proposed Changes** : applique la section « Contrat en mémoire
    partagée » côté lecteur :
    *   ouverture en lecture-écriture, sinon en lecture seule ; vérification par
        `VirtualQuery` de la taille et de l'en-tête ; nouvel essai au plus une
        fois par seconde ;
    *   lecture selon l'algorithme du contrat ; résultat `Fresh`, `Stale`,
        `NotConnected`, `IncompatibleVersion` ou `InvalidHeader` ;
    *   détection d'un changement de `writerGeneration` ; fermeture et
        réouverture si l'en-tête devient incohérent ;
    *   réservation d'une case de lecteur (`processId`, `instanceId`), écriture
        de `status`, `filterProtocolMajor/Minor` et `filterVersion`, mise à
        jour de `lastReadQpc` à chaque lecture, libération à la destruction du
        filtre ; `readerOverflow = 1` si la table est pleine.

##### 20. `src/ShareMyDesktop.Camera.Core/NeutralFrame.cpp` / `.h` (Create)

*   **Type / Scope** : image neutre intégrée.
*   **Proposed Changes** : la ressource binaire NV12 (`neutral_nv12.bin`,
    item 69, intégrée par l'item 23) est chargée une fois
    (`FindResource`/`LoadResource`) ; si le chargement échoue, une image
    gris foncé uni est produite en mémoire (jamais de sortie vide).

##### 21. `src/ShareMyDesktop.Camera.Core/CameraLog.cpp` / `.h` (Create)

*   **Type / Scope** : journal du filtre.
*   **Proposed Changes** : écrit dans
    `%LOCALAPPDATA%\ShareMyDesktop\logs\camera-<exe>-<pid>.log`, 1 Mo puis
    rotation (un fichier `.1`) ; une ligne par événement (chargement, format
    négocié, connexion et perte de l'anneau, passage à l'image neutre et
    cause, erreurs) ; un même événement répété n'est écrit qu'une fois par
    minute. En cas d'échec d'écriture, le journal se désactive sans erreur.

##### 22. `src/ShareMyDesktop.Camera/Registration.cpp`, `dllmain.cpp`, `ShareMyDesktop.Camera.def` (Create, adaptés de Softcam)

*   **Type / Scope** : point d'entrée et enregistrement COM.
*   **Proposed Changes** : `DllRegisterServer` / `DllUnregisterServer`
    enregistrent le CLSID et le filtre dans la catégorie
    `CLSID_VideoInputDeviceCategory` par `IFilterMapper2`. Export
    supplémentaire `SmdGetLayoutInfo` qui renvoie la taille et la position de
    chaque champ du contrat (utilisé par les tests et par le diagnostic).

##### 23. `src/ShareMyDesktop.Camera/ShareMyDesktop.Camera.rc` (Create)

*   **Type / Scope** : ressources.
*   **Proposed Changes** : `assets/neutral_nv12.bin` (item 69) et informations de version
    (`1.0.0`, nom du produit).

##### 24. `src/ShareMyDesktop.Camera/LICENSE-softcam.txt` (Create)

*   **Type / Scope** : licence.
*   **Proposed Changes** : texte de licence MIT de Softcam conservé.

#### Outil de build

##### 25. `tools/NeutralFrameGen/NeutralFrameGen.csproj` et `Program.cs` (Create)

*   **Type / Scope** : console C# lancée à la main.
*   **Proposed Changes** : lit `assets/neutral.png` (1280×720), le convertit en
    NV12 avec le même `Nv12Converter` que l'application (référence au projet
    Core), écrit `assets/neutral_nv12.bin`. À relancer chaque fois que le PNG
    change ; le test `StaticFramesTests` échoue sinon.

#### Bibliothèque C# `ShareMyDesktop.Core`

##### 26. `src/ShareMyDesktop.Core/ShareMyDesktop.Core.csproj` (Create)

*   **Type / Scope** : bibliothèque C#.
*   **Proposed Changes** : `net10.0-windows10.0.19041.0`,
    `SupportedOSPlatformVersion` 10.0.18362.0, `AllowUnsafeBlocks` (copies
    vers la mémoire partagée), dépendances `Vortice.Direct3D11`,
    `Vortice.DXGI`, `Microsoft.Extensions.Logging.Abstractions` (versions dans
    `Directory.Packages.props`). Sans dépendance WPF. Les projections WinRT
    (Windows.Graphics.Capture, Windows.Media.Capture,
    Windows.Graphics.Imaging) viennent du framework cible.

##### 27. `src/ShareMyDesktop.Core/Protocol/FrameRingLayout.cs` (Create)

*   **Type / Scope** : copie C# du contrat.
*   **Proposed Changes** : structures `[StructLayout(LayoutKind.Explicit)]`
    identiques à `smd_protocol.h`, mêmes constantes.

##### 28. `src/ShareMyDesktop.Core/Protocol/FrameRingWriter.cs` (Create)

*   **Type / Scope** : écriture de l'anneau.
*   **Proposed Changes** : applique la section « Contrat en mémoire
    partagée » côté écrivain : création ou ouverture avec le descripteur de
    sécurité, réinitialisation de l'en-tête dans l'ordre du cycle de vie,
    algorithme d'écriture, battement. Porte le verrou de l'écrivain partagé
    avec `Stop` (voir « Verrou de l'écrivain »).

##### 29. `src/ShareMyDesktop.Core/Protocol/QpcClock.cs` et `IClock.cs` (Create)

*   **Type / Scope** : horloge.
*   **Proposed Changes** : `IClock.NowQpc` et conversion en millisecondes ;
    implémentation par `Stopwatch.GetTimestamp()` (même compteur que
    `QueryPerformanceCounter` côté C++). Une horloge factice sert aux tests.

##### 30. `src/ShareMyDesktop.Core/State/BroadcastState.cs`, `BroadcastEvent.cs`, `BroadcastController.cs` (Create)

*   **Type / Scope** : machine à états.
*   **Proposed Changes** : implémente la table état × événement du plan
    technique, qui fait foi (états, raisons et événements, dont `Suspended`,
    `Resumed`, `SourceStalled` et `ReadersLost`). Sortie : la source à
    activer et l'image statique à publier. Les événements passent par une
    file traitée par un seul fil ; `Stop` la contourne.

##### 31. `src/ShareMyDesktop.Core/Sources/IFrameSource.cs` (Create)

*   **Type / Scope** : interface des sources.
*   **Proposed Changes** : démarrage et arrêt asynchrones, accès à la dernière
    texture BGRA et à son numéro, événements `Started` (première image) et
    `Failed(raison)`.

##### 32. `src/ShareMyDesktop.Core/Sources/ScreenSource.cs` (Create)

*   **Type / Scope** : capture d'un moniteur.
*   **Proposed Changes** :
    *   `GraphicsCaptureItem` créé par
        `IGraphicsCaptureItemInterop.CreateForMonitor`, interface obtenue par
        la fabrique d'activation de `GraphicsCaptureItem` (CsWinRT) ;
    *   `IDirect3DDevice` WinRT créé par `CreateDirect3D11DeviceFromDXGIDevice`
        (P/Invoke `d3d11.dll`) à partir de l'appareil de `GpuDevice` ;
    *   `Direct3D11CaptureFramePool.CreateFreeThreaded` (BGRA8, 2 tampons) ;
        texture de chaque image obtenue par
        `IDirect3DDxgiInterfaceAccess.GetInterface` sur `frame.Surface`, copiée
        puis l'image libérée (voir « Sources ») ;
    *   `IsCursorCaptureEnabled = true` sous la garde de version (sinon
        comportement par défaut, qui capture le pointeur) ; bordure laissée par
        défaut ;
    *   `GraphicsCaptureItem.Closed` → `Failed(MonitorLost)` ; recréation du
        pool si la taille du moniteur change ;
    *   horodatage de la dernière image reçue, utilisé par la règle de
        vivacité.

##### 33. `src/ShareMyDesktop.Core/Sources/CameraSource.cs` (Create)

*   **Type / Scope** : relais de la webcam.
*   **Proposed Changes** : `MediaCapture` avec `SharingMode = SharedReadOnly`,
    `StreamingCaptureMode = Video`, `MemoryPreference = Cpu` ;
    `MediaFrameReader` en `Bgra8` ; chaque image est envoyée dans une texture
    GPU réutilisée. Accès refusé par les paramètres de confidentialité de
    Windows → `Failed(CameraAccessDenied)` ; caméra occupée →
    `Failed(CameraBusy)` ; caméra retirée → `Failed(CameraLost)`. La webcam
    est fermée à l'arrêt de la source.

##### 34. `src/ShareMyDesktop.Core/Sources/ImageSource.cs` (Create)

*   **Type / Scope** : image fixe.
*   **Proposed Changes** : décodage par `BitmapDecoder` une fois ; refus des
    images de plus de 8192 px de côté ou de plus de 50 Mo ; mise à l'échelle
    par `BitmapTransform` avec bandes noires (`LetterboxCalculator`),
    conversion par `Nv12Converter`, résultat NV12 gardé en cache. N'utilise
    pas le GPU.

##### 35. `src/ShareMyDesktop.Core/Sources/MonitorEnumerator.cs` et `CameraEnumerator.cs` (Create)

*   **Type / Scope** : listes pour le menu.
*   **Proposed Changes** : moniteurs par `EnumDisplayMonitors` (nom lisible,
    résolution, principal ou non) ; webcams par
    `DeviceInformation.FindAllAsync(VideoCapture)`, en excluant
    « ShareMyDesktop ». Notification de changement (branchement d'écran ou de
    webcam).

##### 36. `src/ShareMyDesktop.Core/Pipeline/GpuDevice.cs` (Create)

*   **Type / Scope** : appareil Direct3D 11.
*   **Proposed Changes** : création avec support BGRA et vidéo sur
    l'adaptateur du moniteur capturé (voir « Fils et Direct3D 11 ») ;
    `SetMultithreadProtected(true)` ; détection de `DXGI_ERROR_DEVICE_REMOVED`
    / `RESET` ; recréation et notification des sources.

##### 37. `src/ShareMyDesktop.Core/Pipeline/LetterboxCalculator.cs` (Create)

*   **Type / Scope** : calcul pur.
*   **Proposed Changes** : à partir de la taille source, renvoie le rectangle
    de destination dans 1280×720 (rapport d'aspect conservé, centré, jamais
    rogné).

##### 38. `src/ShareMyDesktop.Core/Pipeline/GpuScaler.cs` (Create)

*   **Type / Scope** : mise à l'échelle.
*   **Proposed Changes** : `ID3D11VideoProcessor` BGRA → BGRA 1280×720, fond
    noir, rectangle de `LetterboxCalculator` ; repli par rendu d'un
    quadrilatère sur une chaîne de mipmaps si `CheckVideoProcessorFormat`
    refuse le format ; copie vers une texture de lecture (`Staging`) ; `Map`
    et remise du pointeur et du `RowPitch` au convertisseur.
    Implémenté (17/12/2026) : `QuadScaler` (triangle plein écran généré par
    `SV_VertexID`, `GenerateMips`, filtrage trilinéaire, shaders compilés au
    lancement par d3dcompiler_47 via Vortice.D3DCompiler), utilisé si le
    processeur vidéo est absent, refuse le BGRA ou échoue ; repli processeur
    en dernier recours (pas de `MipAutogen` en BGRA). Mesuré sur RTX 3080,
    1920×1080 → 1280×720 : processeur vidéo 3,7 ms, quadrilatère 3,1 ms,
    processeur 17 ms par image. `SHAREMYDESKTOP_SCALER=quad|cpu` force un
    repli (diagnostic).

##### 39. `src/ShareMyDesktop.Core/Pipeline/Nv12Converter.cs` (Create)

*   **Type / Scope** : conversion de couleur.
*   **Proposed Changes** : BGRA → NV12, BT.709 plage limitée, chroma moyennée
    sur 2×2 ; lit la source ligne par ligne selon son `RowPitch` ; vectorisée
    (`Vector128`/`Vector256`), avec un chemin scalaire de référence utilisé
    par les tests ; écrit directement dans le tampon de l'anneau.

##### 40. `src/ShareMyDesktop.Core/Pipeline/StaticFrames.cs` (Create)

*   **Type / Scope** : images neutre et « indisponible ».
*   **Proposed Changes** : charge l'image neutre depuis `neutral_nv12.bin`
    (ressource intégrée, identique à celle du filtre) et convertit
    `unavailable.png` une fois en NV12. Aucun texte de raison n'est ajouté au
    flux. Pour un état donné, renvoie l'image de la colonne « Image publiée »
    de la table état × événement.

##### 41. `src/ShareMyDesktop.Core/Pipeline/FramePipeline.cs` (Create)

*   **Type / Scope** : boucle de production.
*   **Proposed Changes** : fil dédié cadencé à 24 i/s (minuterie d'attente
    haute résolution, `CreateWaitableTimerEx` avec
    `CREATE_WAITABLE_TIMER_HIGH_RESOLUTION`) ; à chaque tour : battement,
    contrôle de vivacité (pointeur, voir « Détection des ruptures ») qui peut
    émettre `SourceStalled`, puis, sous le verrou de l'écrivain et après
    vérification de l'état : si la source active a une nouvelle texture →
    échelle, conversion, publication ; sinon republication de la dernière
    image convertie ; sans source → image statique de l'état. Mesure les
    images par seconde réelles et le temps par étape (exposés à l'écran
    « État » et au journal toutes les 60 s).

##### 42. `src/ShareMyDesktop.Core/System/SessionWatcher.cs` (Create)

*   **Type / Scope** : événements du système.
*   **Proposed Changes** : traduit en `BroadcastEvent` les signaux du tableau
    « Détection des ruptures » (session, bureau sécurisé, affichage, veille).
    Une fenêtre de messages cachée, sur un fil dédié, sert de récepteur.

##### 43. `src/ShareMyDesktop.Core/System/SingleInstance.cs` (Create)

*   **Type / Scope** : instance unique.
*   **Proposed Changes** : mutex `Local\ShareMyDesktop.App` ; si déjà pris,
    signale l'instance existante par un événement nommé
    (`Local\ShareMyDesktop.Activate`) et se ferme.

##### 44. `src/ShareMyDesktop.Core/Settings/AppSettings.cs` et `SettingsStore.cs` (Create)

*   **Type / Scope** : réglages.
*   **Proposed Changes** : schéma (type, valeur par défaut) : `version` (entier,
    1), `hotkey` (texte, `"Ctrl+Alt+Shift+S"`), `chosenImagePath` (texte ou
    `null`, `null`), `lastMonitorDeviceName` (texte ou `null`, `null` ;
    pré-sélection du menu seulement), `firstScreenTipShown` (booléen,
    `false`), `trayPinTipShown` (booléen, `false`), `logLevel` (texte,
    `"Information"`) ; JSON par `System.Text.Json` (génération de source) ; fichier illisible ou version inconnue → valeurs par défaut
    et journal ; écriture atomique (fichier temporaire puis remplacement). La
    source active n'est jamais enregistrée.

##### 45. (supprimé)

*   **Proposed Changes** : le fournisseur de journal maison est remplacé par
    `Serilog.Extensions.Logging.File`, configuré dans `App.xaml.cs` (item 50).

##### 46. `src/ShareMyDesktop.Core/Diagnostics/DiagnosticExporter.cs` (Create)

*   **Type / Scope** : export du diagnostic.
*   **Proposed Changes** : ZIP
    `ShareMyDesktop-diagnostic-AAAAMMJJ-HHMMSS.zip` dans
    `%LOCALAPPDATA%\ShareMyDesktop\diagnostics\`, caviardé comme décrit dans
    le plan technique, contenant
    `summary.txt` (versions application, filtre et protocole ; build de
    Windows ; moniteurs ; caméras vues par DirectShow ; état de
    l'enregistrement du filtre ; état de l'en-tête et des lecteurs ; état
    courant de la machine à états ; dernière erreur), `settings.json` et les
    journaux de l'application et du filtre. Aucune image.

##### 47. `src/ShareMyDesktop.Core/Diagnostics/FilterRegistrationProbe.cs` et `DirectShowDeviceLister.cs` (Create)

*   **Type / Scope** : vérifications pour « État » et diagnostic.
*   **Proposed Changes** : lecture de la clé du CLSID dans `HKLM` (chemin de
    la DLL, existence du fichier, version du fichier) et de l'inscription dans
    la catégorie vidéo ; énumération des caméras DirectShow
    (`ICreateDevEnum`) par interop COM.
    Implémenté (17/12/2026) : l'écran « État » dit si la caméra
    « ShareMyDesktop » est vue par les applications DirectShow et liste les
    caméras vues (webcams matérielles repérées par leur `DevicePath`) ; repli
    sur la lecture du registre si l'interop COM échoue (diagnostic).

#### Application WPF `ShareMyDesktop.App`

##### 48. `src/ShareMyDesktop.App/ShareMyDesktop.App.csproj` (Create)

*   **Type / Scope** : application WPF.
*   **Proposed Changes** : même cible que Core, `UseWPF`, publication
    autonome x64 (`SelfContained`, sans découpage), dépendances
    `H.NotifyIcon.Wpf`, `Serilog.Extensions.Logging.File` et
    `Microsoft.Extensions.Logging`, icône `app.ico`, ressources
    `neutral_nv12.bin` et `unavailable.png`.

##### 49. `src/ShareMyDesktop.App/app.manifest` (Create)

*   **Type / Scope** : manifeste.
*   **Proposed Changes** : `PerMonitorV2`, `asInvoker` (aucune élévation),
    systèmes pris en charge Windows 10 et 11.

##### 50. `src/ShareMyDesktop.App/App.xaml` / `App.xaml.cs` (Create)

*   **Type / Scope** : démarrage.
*   **Proposed Changes** : instance unique ; création du journal (Serilog :
    `app-.log` avec roulement, 5 Mo par fichier, 5 fichiers gardés), des
    réglages, de l'anneau, du pipeline, de la machine à états en `Neutral` ;
    conseil d'épinglage de l'icône au premier lancement ;
    aucune fenêtre principale ; à la fermeture, publication de l'image neutre
    puis libération de la mémoire partagée.

##### 51. `src/ShareMyDesktop.App/Tray/TrayIconController.cs` et `TrayMenu.xaml` (Create)

*   **Type / Scope** : icône de notification et menu.
*   **Proposed Changes** : menu unique décrit dans le plan technique ;
    sous-menus « Mon écran » (liste à jour des moniteurs) et « Image » ;
    « Ma caméra » grisé avec infobulle si aucune webcam ; icône et infobulle
    suivant `BroadcastController` ; notification Windows en cas de passage en
    `Unavailable`.

##### 52. `src/ShareMyDesktop.App/Hotkeys/HotkeyService.cs` (Create)

*   **Type / Scope** : raccourci global.
*   **Proposed Changes** : `RegisterHotKey` sur une fenêtre de messages créée
    sur un fil dédié ; par défaut Ctrl+Alt+Maj+S → `Stop` en contournant la
    file d'événements (voir « Raccourci global ») ; journalise l'heure QPC de
    l'appui ; échec d'enregistrement signalé avec proposition d'une autre
    combinaison.

##### 53. `src/ShareMyDesktop.App/Views/PreviewWindow.xaml` / `.cs` (Create)

*   **Type / Scope** : aperçu.
*   **Proposed Changes** : petite fenêtre redimensionnable, toujours au premier
    plan en option ; affiche l'image lue par `FrameRingInspector` (item 70)
    5 fois par seconde, en BGRA 640×360, dans un `WriteableBitmap`.

##### 54. `src/ShareMyDesktop.App/Views/StatusWindow.xaml` / `.cs` (Create)

*   **Type / Scope** : écran « État ».
*   **Proposed Changes** : contenu décrit dans le plan technique (interface
    WPF), lu par `FrameRingInspector` une fois par seconde, plus l'état de
    l'enregistrement du filtre ; bouton « Exporter le diagnostic » qui ouvre
    l'Explorateur sur le fichier produit.

##### 55. `src/ShareMyDesktop.App/Views/SettingsWindow.xaml` / `.cs` (Create)

*   **Type / Scope** : réglages.
*   **Proposed Changes** : raccourci d'arrêt, image choisie (sélection,
    retour à l'image neutre), lien vers le dossier des journaux. Accessible
    entièrement au clavier.

##### 56. `src/ShareMyDesktop.App/Views/ScreenTipWindow.xaml` / `.cs` (Create)

*   **Type / Scope** : conseil d'usage.
*   **Proposed Changes** : affiché à la première diffusion de l'écran et à
    chaque fois que l'écran diffusé est le seul moniteur ; case « Ne plus
    afficher » (sauf pour le cas « seul moniteur »).
    Implémenté (17/12/2026) : la case « Ne plus afficher » vaut pour la
    première diffusion de chaque lancement ; la fenêtre ne prend pas le focus
    et s'affiche si possible sur un autre moniteur que celui diffusé.

##### 57. `src/ShareMyDesktop.App/Resources/Strings.resx` (Create)

*   **Type / Scope** : textes de l'interface (français).
*   **Proposed Changes** : tous les libellés et infobulles, et une entrée par
    raison d'indisponibilité, en trois parties :

    | Raison | Ce qui s'est passé | Ce que voient les autres | Quoi faire |
    | --- | --- | --- | --- |
    | `SessionLocked` | Votre session est verrouillée ou déconnectée. | L'image « diffusion en pause ». | Déverrouillez, puis choisissez à nouveau votre écran. |
    | `SecureDesktop` | Une demande d'autorisation Windows (UAC) est affichée. | L'image « diffusion en pause ». | Répondez à la demande, puis choisissez à nouveau votre écran. |
    | `Suspended` | L'ordinateur s'est mis en veille. | L'image « diffusion en pause ». | Choisissez à nouveau votre écran. |
    | `MonitorLost` | L'écran diffusé a été débranché ou désactivé. | L'image « diffusion en pause ». | Choisissez un autre écran dans le menu. |
    | `CaptureStalled` | La capture de l'écran ne répond plus. | L'image « source indisponible ». | Choisissez à nouveau votre écran ; si cela se répète, exportez le diagnostic. |
    | `GpuDeviceLost` | Le pilote graphique a redémarré. | L'image « source indisponible ». | Choisissez à nouveau votre source. |
    | `CameraLost` | La webcam a été débranchée. | L'image « source indisponible ». | Rebranchez-la ou choisissez une autre source. |
    | `CameraBusy` | La webcam est utilisée par une autre application en mode exclusif. | L'image « source indisponible ». | Fermez l'autre application, puis choisissez « Ma caméra ». |
    | `CameraAccessDenied` | Windows refuse l'accès à la webcam. | L'image « source indisponible ». | Autorisez l'accès dans Paramètres > Confidentialité > Caméra. |
    | Ancien filtre chargé | Une ancienne version de la caméra est encore chargée dans <processus>. | L'image « diffusion en pause ». | Fermez <processus>, puis rouvrez-le. |

#### Console de test du jalon 1

##### 58. `tools/TestPatternWriter/TestPatternWriter.csproj` et `Program.cs` (Create)

*   **Type / Scope** : console C#.
*   **Proposed Changes** : utilise `FrameRingWriter` pour publier une mire
    animée (barres de couleur, compteur d'images, heure) à 24 i/s ; option
    `--screen <n>` pour le jalon 2 (capture et mesure). Gardée ensuite comme
    outil de diagnostic du filtre.

#### Installateur

##### 59. `installer/ShareMyDesktop.Installer.wixproj` (Create)

*   **Type / Scope** : projet WiX v5.
*   **Proposed Changes** : MSI x64 pour toute la machine, référence aux sorties
    publiées de l'application et du filtre. Signature (`signtool`, certificat
    passé en paramètre) des fichiers `.exe` et `.dll` avant l'empaquetage,
    puis du MSI.
    Implémenté (17/12/2026) : la version du MSI vient de `Version`
    (`Directory.Build.props`) ; le MSI est écrit dans
    `artifacts/installer/ShareMyDesktop-<version>-x64.msi`. La chaîne
    complète est dans `installer/build.ps1` : MSBuild de la solution,
    `dotnet publish`, copie du filtre, signature facultative
    (`-CertificateThumbprint` ou `-PfxPath`, horodatage RFC 3161) de
    `ShareMyDesktop.exe`, `ShareMyDesktop.dll`, `ShareMyDesktop.Core.dll` et
    du filtre, MSI, signature du MSI. Sans certificat, rien n'est signé
    (avertissement).

##### 60. `installer/Package.wxs` (Create)

*   **Type / Scope** : définition du paquet.
*   **Proposed Changes** :
    *   `UpgradeCode` constant, `MajorUpgrade` (installer une nouvelle version
        remplace l'ancienne) ;
    *   condition de lancement : 64 bits et build Windows ≥ 18362 ;
    *   fichiers dans `ProgramFiles64Folder\ShareMyDesktop\` (application) et
        `...\camera\` (filtre) ; raccourci dans le menu Démarrer ;
    *   `CustomAction` `RegisterFilter` (`Execute="deferred"`,
        `Impersonate="no"`, `Return="check"`) qui lance `regsvr32.exe /s` sur
        le filtre, planifiée après `InstallFiles` ; `RollbackRegisterFilter`
        (`Execute="rollback"`, `regsvr32.exe /u /s`) juste avant elle ;
        `UnregisterFilter` (`regsvr32.exe /u /s`) avant `RemoveFiles` à la
        désinstallation ;
    *   gestionnaire de redémarrage pour proposer de fermer Teams si la DLL est
        chargée.
    Implémenté (17/12/2026) : `WixToolset.Sdk` 5.0.2 (sans le contrat OSMF
    exigé à partir de la v6), interface `WixUI_Minimal` en français avec
    `installer/License.rtf`. Les actions passent par `WixQuietExec` (ligne
    de commande préparée par `SetProperty`) : rien ne s'affiche, la sortie de
    regsvr32 va dans le journal MSI. `RemoveExistingProducts` est placé avant
    `InstallInitialize` : une mise à jour désenregistre l'ancien filtre, puis
    enregistre le nouveau. `util:CloseApplication` ferme
    `ShareMyDesktop.exe` (arrêt forcé après 5 s) avant une mise à jour ou une
    désinstallation. L'application est reprise de `artifacts/publish/app`
    par `<Files>` (417 fichiers, runtime .NET inclus) ; ICE43 et ICE57 sont
    ignorés (faux positifs pour le raccourci d'un paquet perMachine).

#### Tests

##### 61. `tests/ShareMyDesktop.Core.Tests/ShareMyDesktop.Core.Tests.csproj` (Create)

*   **Type / Scope** : tests xUnit, couverture par `coverlet.collector`.
*   **Proposed Changes** : référence Core ; `ProjectReference` vers le
    vcxproj du filtre avec `ReferenceOutputAssembly=false`, et copie de
    `ShareMyDesktop.Camera.dll` dans le dossier de sortie pour le test de
    disposition (le filtre est donc construit avant les tests). Aides de test
    partagées : `FakeClock`, `FakeFrameSource`, `FakeSessionEvents`,
    `InMemoryRing` (anneau sur un tableau d'octets, sans objet nommé).

##### 62. `tests/ShareMyDesktop.Core.Tests/BroadcastControllerTests.cs`, `StaticFramesTests.cs`, `SessionWatcherTests.cs` (Create)

*   **Type / Scope** : tests de la machine à états et des chemins de sûreté.
*   **Proposed Changes** :
    *   chaque ligne de la table état × événement, et une combinaison absente
        qui laisse l'état inchangé ; démarrage toujours en `Neutral` ; `Stop`
        depuis chaque état ; verrouillage, UAC ou veille puis retour →
        `Neutral` (pas de reprise) ; `ReadersLost` seulement après 5 s et
        après qu'un lecteur a été vu, jamais avec `readerOverflow` ;
        `IsScreenBroadcasting` faux avant `SourceStarted` ;
    *   `StaticFramesTests` : image servie pour chaque état de la table ;
        image neutre égale octet par octet à `assets/neutral_nv12.bin`, et à
        la conversion de `assets/neutral.png` par `Nv12Converter` ;
    *   `SessionWatcherTests` : chaque message simulé du tableau « Détection
        des ruptures » donne l'événement attendu.

##### 63. `tests/ShareMyDesktop.Core.Tests/FrameRingWriterTests.cs` (Create)

*   **Type / Scope** : tests du contrat côté écriture.
*   **Proposed Changes** : en-tête initialisé selon la table ; séquence n
    écrite dans le tampon n mod 3, jamais dans le tampon publié ; seqlock pair
    après publication ; battement mis à jour ; lecteurs expirés après 2 s
    (horloge factice) ; **objet existant rouvert** : un lecteur simulé garde
    l'objet ouvert, l'écrivain est fermé puis recréé, `writerGeneration`
    augmente et la publication reprend ; descripteur de sécurité appliqué.

##### 64. `tests/ShareMyDesktop.Core.Tests/ProtocolLayoutTests.cs` (Create)

*   **Type / Scope** : cohérence C / C#.
*   **Proposed Changes** : appelle `SmdGetLayoutInfo` de la DLL du filtre et
    compare chaque taille et position à `FrameRingLayout`.

##### 65. `tests/ShareMyDesktop.Core.Tests/Nv12ConverterTests.cs` (Create)

*   **Type / Scope** : tests unitaires (jalon 1).
*   **Proposed Changes** : noir → Y 16 / UV 128, blanc → Y 235, couleurs
    primaires BT.709 ; source avec un `RowPitch` plus grand que 1280 × 4 ;
    chemin vectoriel identique au chemin scalaire sur des images aléatoires.

##### 65b. `tests/ShareMyDesktop.Core.Tests/LetterboxCalculatorTests.cs`, `FramePipelineTests.cs` (Create)

*   **Type / Scope** : tests unitaires (jalon 2).
*   **Proposed Changes** :
    *   bandes noires : 16:9, 16:10, 21:9, 32:9, 4:3, portrait ; jamais de
        rognage ;
    *   pipeline (source, horloge et `InMemoryRing` factices) : aucune image
        d'écran publiée après `Stop`, même si la source livre une image
        pendant l'arrêt ; `SourceStalled` émis quand le pointeur bouge sans
        image pendant 1 s, et pas sur un écran immobile sans mouvement du
        pointeur ; republication de la dernière image sans nouvelle texture ;
        image statique de l'état sans source.

##### 65c. `tests/ShareMyDesktop.Core.Tests/SettingsStoreTests.cs` (Create)

*   **Type / Scope** : tests unitaires (jalon 3).
*   **Proposed Changes** : fichier corrompu, version inconnue, moniteur
    disparu → valeurs par défaut ; écriture atomique.

##### 65d. `tests/ShareMyDesktop.Core.Tests/DiagnosticExporterTests.cs` (Create)

*   **Type / Scope** : tests unitaires (jalon 5).
*   **Proposed Changes** : l'archive ne contient aucun fichier image et
    contient tous les éléments attendus ; chemin de l'image choisie réduit au
    nom de fichier ; noms de machine et d'utilisateur caviardés.

##### 66. `tests/ShareMyDesktop.Camera.Tests/ShareMyDesktop.Camera.Tests.vcxproj` et `FrameRingReaderTests.cpp`, `MediaTypeTests.cpp`, `NeutralFrameTests.cpp`, `CameraLogTests.cpp` (Create)

*   **Type / Scope** : tests C++ (GoogleTest, paquet NuGet de Microsoft),
    liés à la bibliothèque statique `ShareMyDesktop.Camera.Core` (item 67) et
    aux sources du filtre.
*   **Proposed Changes** :
    *   anneau créé par le test : image récente lue ; battement de plus de
        500 ms ou nul → `Stale` ; objet absent → `NotConnected` ; version
        majeure différente → `IncompatibleVersion` et `status = 1` ; version
        mineure supérieure → lecture normale ; taille trop petite →
        `InvalidHeader` ; ouverture en lecture seule → lecture sans case ;
    *   changement de `writerGeneration` → relecture ; écrivain relancé
        pendant la lecture → reprise ;
    *   test à deux fils : un écrivain publie en continu un motif propre à
        chaque image, le lecteur vérifie le motif ; aucune image déchirée
        acceptée ;
    *   case de lecteur réservée puis libérée ; table pleine → lecture sans
        case et `readerOverflow = 1` ;
    *   filtre : un seul type de média NV12 1280×720 ; tout autre type
        refusé ; image neutre servie sans anneau ;
    *   `NeutralFrameTests` : ressource absente → gris uni, jamais de sortie
        vide ;
    *   `CameraLogTests` : dossier non inscriptible → journal désactivé sans
        erreur ; rotation à 1 Mo ; un même événement écrit au plus une fois par
        minute.

#### Ajouts de la revue

##### 67. `src/ShareMyDesktop.Camera.Core/ShareMyDesktop.Camera.Core.vcxproj` (Create)

*   **Type / Scope** : bibliothèque statique C++.
*   **Proposed Changes** : contient `FrameRingReader`, `NeutralFrame` et
    `CameraLog` (items 19 à 21) ; mêmes options que le filtre (C++20,
    `/W4 /WX`, `/analyze` en Release, CRT statique). Liée par le filtre et par
    les tests C++.

##### 68. `tools/dev/register-filter.ps1` et `tools/dev/unregister-filter.ps1` (Create)

*   **Type / Scope** : scripts de développement.
*   **Proposed Changes** : demandent l'élévation, puis lancent
    `regsvr32.exe /s` (ou `/u /s`) sur la DLL Debug ou Release choisie par un
    paramètre `-Configuration`. Permettent les essais des jalons 1 à 5 avant
    l'installateur.

##### 69. `assets/neutral_nv12.bin` (Create)

*   **Type / Scope** : image neutre NV12 1280×720 (1 382 400 octets),
    versionnée.
*   **Proposed Changes** : produite par `NeutralFrameGen` (item 25) à partir de
    `assets/neutral.png` ; intégrée au filtre (item 23) et à l'application
    (item 48).

##### 70. `src/ShareMyDesktop.Core/Protocol/FrameRingInspector.cs` (Create)

*   **Type / Scope** : lecture C# de l'anneau.
*   **Proposed Changes** : vue en lecture seule de la même projection en
    mémoire, avec l'algorithme de lecture du contrat ; copie de la dernière
    image pour l'aperçu (5 fois par seconde, conversion NV12 → BGRA
    640×360) ; lecture de l'en-tête, des cases de lecteurs, de leur `status`
    et de `readerOverflow` pour l'écran « État » (une fois par seconde) et le
    diagnostic. Testé dans `FrameRingWriterTests` (lecture après écriture).

### Verification Plan

*   **Compilation/Build** : `msbuild ShareMyDesktop.sln -restore
    -p:Configuration=Release -p:Platform=x64` (Visual Studio 2022 ou plus
    récent ; ordre de construction imposé par les dépendances de projet), puis
    `dotnet publish src/ShareMyDesktop.App -c Release -r win-x64
    --self-contained`, signature des fichiers, build du MSI.
*   **Unit Tests** : `dotnet test tests/ShareMyDesktop.Core.Tests
    --no-build -c Release --collect:"XPlat Code Coverage"` (après le build
    MSBuild, qui a construit la DLL du filtre) ;
    `vstest.console x64\Release\ShareMyDesktop.Camera.Tests.dll`.
*   **Static Analysis & Linting** : avertissements traités comme erreurs en C#
    (analyseurs .NET, dont CA1416) et en C++ (`/W4 /WX`, `/analyze`, sauf la
    bibliothèque BaseClasses non modifiée) ; `dotnet format <projet>.csproj
    --verify-no-changes` pour chaque projet C# (pas sur la solution, qui
    contient des vcxproj).
*   **Test Coverage Requirement** : mesurée par `coverlet.collector`, seuil
    vérifié par `reportgenerator` : 90 % des lignes et toutes les lignes de la
    table pour `BroadcastController` ; 85 % des lignes pour `Protocol/`,
    `Nv12Converter`, `StaticFrames` et `FramePipeline`. Le reste (sources, GPU,
    interface) est couvert par les essais manuels.
*   **Mesures des délais** (heures QPC du journal) :
    *   200 ms : appui sur le raccourci → publication de l'image neutre ;
    *   500 ms : arrêt de la console ou de l'application → première image
        neutre servie, d'après le journal du filtre ;
    *   1 s (CUJ 1) : clic dans le menu → première image d'écran publiée.
*   **Critère de lisibilité** : réunion à 4 flux ; pour 10 situations, un
    observateur dit à quelle étape d'un exercice se trouve chaque participant ;
    au moins 9 bonnes réponses sur 10. Les conditions (versions de Windows et
    de Teams, résolutions, réseau) sont consignées dans ce document.
*   **E2E/Integration (manuel, sur Windows 11 et Windows 10 22H2)** :
    *   jalon 1 : critères go/no-go de l'« Ordre de réalisation » ; contrôle
        rapide possible avec `ffmpeg -f dshow -i video="ShareMyDesktop"` ;
    *   jalon 2 : sur le portable le plus modeste (modèle de processeur et de
        GPU relevés), écran 1080p puis 4K, immobile puis animé (vidéo plein
        écran), pendant une réunion Teams réelle : charge processeur et GPU de
        ShareMyDesktop et de Teams (Gestionnaire des tâches, moyenne sur
        60 s), images par seconde réelles, temps par étape du pipeline ; règle
        de décision du Budget de ressources ; le budget G9 confirmé est inscrit
        dans ce document ;
    *   parcours CUJ 1 à 5 sur les deux systèmes ;
    *   ruptures : chaque ligne du tableau « Détection des ruptures » avec son
        test d'acceptation, plus raccourci depuis Teams au premier plan,
        application tuée par le Gestionnaire des tâches, webcam débranchée,
        webcam déjà utilisée par Teams ; vérifier à chaque fois qu'aucune image
        figée de l'écran n'est envoyée ;
    *   mise à jour de l'application pendant que Teams lit la caméra : la
        nouvelle application reprend la diffusion ; ancien filtre chargé avec
        une version majeure différente : message dans l'écran « État » ;
    *   installation, mise à jour avec Teams ouvert, désinstallation : aucune
        caméra fantôme dans Teams après désinstallation ; utilisation courante
        sans droits administrateur.

--------------------------------------------------------------------------------

<!-- Provenance: Indicates initial structural drafting via EGM. -->

*Drafted with EGM*
