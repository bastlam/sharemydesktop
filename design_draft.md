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
diffuse l'image neutre. Pendant la capture de l'écran, Windows dessine une
bordure jaune autour du moniteur capturé, et une icône dans la zone de
notification indique que l'écran est diffusé.

La version 1 vise Windows 11 et Windows 10 (build 1903 ou plus), en x64.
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
    (testé), mais elle est trop compliquée à installer et à configurer (scènes,
    sources) pour des collègues non spécialistes ;
*   ManyCam et XSplit VCam sont des produits commerciaux, sous licence payante ;
*   le partage natif de Teams, « Prendre le contrôle » et Assistance rapide ne
    montrent qu'un écran à la fois.

**Ce que l'on perd en passant par une webcam.** Teams compresse le flux comme
une vidéo de visage et peut réduire sa résolution. Le texte fin d'un écran
1440p ou 4K devient illisible en 720p. Le test réalisé montre qu'à 2 puis à 4
flux, on voit bien où en est chaque participant, à 20–24 images par seconde.
ShareMyDesktop sert donc à **suivre** ce que font les autres, pas à **lire**
le détail de leur écran. Pour la lecture fine, on revient au partage classique
de Teams.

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
    indisponible », jamais à une image figée de l'écran :
    *   clic sur « Arrêter » ou raccourci global : la diffusion de l'écran
        cesse dès l'image suivante (valeur cible : moins de 200 ms, à confirmer
        au test) ;
    *   application fermée ou plantée : le filtre lui-même sert l'image neutre
        dès qu'il ne reçoit plus d'image récente (valeur cible : 500 ms sans
        image, à confirmer) ;
    *   moniteur débranché, écran verrouillé, invite UAC : image neutre ; la
        raison n'apparaît que dans l'application, jamais dans le flux ;
    *   autre échec de capture (périphérique graphique perdu, webcam perdue ou
        occupée) : image « source indisponible ».
*   **G4 — Diffusion visible.** Pendant la capture de l'écran, la bordure jaune
    native de Windows entoure le moniteur capturé, et l'icône de la zone de
    notification change d'aspect. Cet indicateur est calculé à partir de l'état
    réel de la capture, pas à partir du dernier clic.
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
    image pour tenir la cadence). Le budget processeur sur le poste le plus
    modeste est fixé dans le plan technique.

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
    qui le laisse penser).
*   **Responsable de maintenance et critère d'arrêt.** À nommer (par exemple :
    on arrête si Teams propose le partage simultané natif).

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
*   **Then** : l'image suivante envoyée à Teams est l'image neutre ; la bordure
    jaune disparaît ; l'icône revient à l'état « non diffusé ».

### CUJ 3 : Repli automatique

*   **Given** : l'écran est diffusé.
*   **When** : l'application plante, ou le moniteur est débranché, ou
    l'utilisateur verrouille sa session.
*   **Then** : Teams ne perd pas la caméra et ne montre jamais une image figée
    de l'écran ; il reçoit l'image neutre. La raison (application arrêtée,
    moniteur perdu, écran verrouillé) n'apparaît que dans l'application.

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

*   **Nom** : `Local\ShareMyDesktop.Frames.v1`. Le préfixe `Local\` limite
    l'objet à la session Windows de l'utilisateur. Le filtre tourne dans
    Teams ou dans le navigateur, donc sous le même compte et dans la même
    session que l'application : la sécurité par défaut du créateur suffit, et
    un autre utilisateur de la machine ne peut pas l'ouvrir. **À vérifier** :
    le processus de capture vidéo de Chrome et Edge (et de la WebView2 du
    nouveau Teams) peut ouvrir cet objet ; la caméra d'OBS, qui fonctionne de
    la même façon, le laisse penser.
*   **Créateur** : l'application crée la mémoire à son démarrage et la garde
    ouverte jusqu'à sa fermeture. Le filtre ne la crée jamais : s'il ne la
    trouve pas, il sert l'image neutre et réessaie de l'ouvrir une fois par
    seconde.
*   **En-tête** (taille fixe, alignée sur 64 octets) :
    *   `magic` (« SMD1 »), `protocolMajor`, `protocolMinor`, `headerSize` ;
    *   `width` = 1280, `height` = 720, `pixelFormat` = NV12,
        `frameRateNumerator` / `frameRateDenominator` ;
    *   `writerProcessId`, `writerHeartbeatQpc` (compteur haute précision de
        Windows, mis à jour à chaque tour de la boucle d'écriture) ;
    *   `latestSequence` : numéro de la dernière image publiée ;
    *   pour chacun des 3 tampons : `sequence`, `timestampQpc`, `contentKind`
        (Écran, Caméra, Image, Neutre, Indisponible) ;
    *   une **table des lecteurs** de 16 cases : `processId`,
        `lastReadQpc`.
*   **Écriture** : l'application écrit toujours dans un tampon qui n'est pas
    le dernier publié, puis publie son numéro de séquence par une écriture
    atomique dans `latestSequence`. Chaque tampon a un compteur pair/impair
    (« seqlock ») : le lecteur vérifie que le compteur n'a pas changé pendant sa
    copie, sinon il reprend le tampon précédent. Aucun verrou n'est partagé :
    un processus qui plante ne bloque jamais l'autre.
*   **Lecture** : à chaque image que Teams demande, le filtre copie le tampon
    publié. Si `writerHeartbeatQpc` a plus de **500 ms**, ou si l'en-tête est
    absent ou d'une version majeure inconnue, il sert son image neutre
    intégrée.
*   **Lecteurs** : chaque instance du filtre réserve une case de la table
    (comparaison atomique sur `processId`) et met à jour `lastReadQpc` à chaque
    image. L'application compte comme lecteurs actifs les cases mises à jour
    depuis moins de 2 s. Une case abandonnée par un processus planté expire
    seule.
*   **Versions** : un changement de `protocolMajor` casse la compatibilité (le
    filtre sert alors l'image neutre et écrit l'écart dans son journal). Un
    changement de `protocolMinor` ajoute seulement des champs en fin d'en-tête,
    signalés par `headerSize` ; les deux côtés ignorent ce qu'ils ne
    connaissent pas. Le filtre, rarement modifié, et l'application, mise à jour
    plus souvent, restent compatibles dans les deux sens.
*   **Définition partagée** : le contrat est décrit une seule fois dans un
    fichier d'en-tête C (`smd_protocol.h`) et dans sa copie C# ; un test
    vérifie que tailles et positions des champs sont identiques.

### Le filtre caméra (fork de Softcam)

*   **Identité fixe** : nom affiché « ShareMyDesktop », CLSID constant défini
    une fois pour toutes. Teams mémorise la caméra par son nom ; ni l'un ni
    l'autre ne change d'une version à l'autre.
*   **Format unique** : le filtre ne propose qu'un seul type de média, NV12
    1280×720 à 24 i/s. La négociation RGB24 de Softcam est remplacée. Teams ne
    voit donc jamais le format changer, quelle que soit la source.
*   **Horloge** : le filtre produit les images à la cadence annoncée et les
    horodate lui-même ; il répète la dernière image si l'application n'en a pas
    publié de nouvelle entre-temps.
*   **Image neutre intégrée** : une image NV12 1280×720 compilée dans la DLL
    (logo et texte « ShareMyDesktop — diffusion en pause »). C'est la même
    image que l'application utilise comme source « Image » par défaut.
*   **Journal** : un fichier par processus hôte dans
    `%LOCALAPPDATA%\ShareMyDesktop\logs\camera-<processus>-<pid>.log`, limité
    en taille (1 Mo, puis rotation). Il note le chargement, la négociation du
    format, l'ouverture de la mémoire partagée, les passages à l'image neutre et
    leur cause. Il n'écrit jamais à chaque image.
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
    (par exemple le réglage du pointeur, ajouté en 2004) sont testées à
    l'exécution avant usage.
*   **Machine à états (`BroadcastController`)** : les états sont `Neutral`,
    `Screen(moniteur)`, `Camera`, `Image(fichier)` et `Unavailable(raison)`.
    *   L'application démarre toujours en `Neutral`.
    *   « Arrêter » (menu ou raccourci) passe en `Neutral` depuis n'importe quel
        état, avant toute autre action.
    *   Verrouillage de session ou bureau sécurisé (invite UAC) : passage en
        `Unavailable`, capture arrêtée, **image neutre** dans le flux. Au retour,
        **l'écran n'est pas repris automatiquement** : l'état devient `Neutral`
        et l'utilisateur doit choisir à nouveau son écran.
    *   Moniteur perdu : `Unavailable`, **image neutre** dans le flux.
    *   Perte du périphérique graphique, webcam débranchée ou occupée :
        `Unavailable`, image « source indisponible » dans le flux.
    *   Dans tous les cas, la raison n'est affichée que dans l'application
        (icône, notification Windows, écran « État »), jamais dans le flux.
    *   Passage de 1 lecteur ou plus à 0 lecteur pendant la diffusion de
        l'écran : retour en `Neutral` (la capture s'arrête, la bordure jaune
        disparaît).
    *   L'indicateur « je diffuse » vient de l'état réel : `Screen` n'est
        affiché qu'une fois la session de capture démarrée et la première image
        reçue.
*   **Sources (`IFrameSource`)** : chacune livre une texture GPU BGRA, ou rien.
    *   `ScreenSource` : Windows.Graphics.Capture sur un moniteur entier
        (`CreateForMonitor`), pool d'images libre de thread, 2 tampons, pointeur
        visible, bordure jaune laissée active. Windows ne livre une image que
        si l'écran change : un écran immobile ne coûte presque rien.
    *   `CameraSource` : MediaCapture en mode partagé en lecture
        (`SharedReadOnly`), ouvert seulement quand la source est active et
        fermé à la bascule. La caméra « ShareMyDesktop » est exclue de la liste
        des webcams (sinon le flux se filmerait lui-même). L'image reçue
        (MJPEG, YUY2 ou NV12 selon la webcam) est convertie en BGRA par
        MediaFrameReader puis envoyée au GPU.
    *   `ImageSource` : l'image choisie (taille limitée à l'import) est
        décodée une fois par WIC ; le résultat NV12 est gardé en cache.
*   **Pipeline** : une boucle à 24 i/s prend la dernière texture de la source
    active :
    1.  `GpuScaler` réduit l'image en 1280×720 BGRA avec le processeur vidéo
        Direct3D 11 (meilleure qualité qu'un simple rééchantillonnage pour
        réduire un écran 4K), avec bandes noires pour garder le rapport
        d'aspect, jamais de rognage ;
    2.  copie vers une texture de lecture (3,7 Mo) ;
    3.  `Nv12Converter` convertit en NV12 (BT.709, plage limitée) avec les
        instructions vectorielles de .NET, directement dans le tampon de
        l'anneau ;
    4.  `FrameRingWriter` publie l'image et met à jour le battement.
    Si la source ne livre rien de nouveau, la boucle republie la dernière image
    convertie sans repasser par le GPU. En cas d'échec de capture, elle publie
    l'image statique de l'état (neutre ou « source indisponible », selon la
    raison), jamais l'ancienne image de l'écran. La
    perte du périphérique Direct3D (mise à jour de pilote, changement de carte)
    est traitée en recréant l'appareil et la source ; la machine à états passe
    en `Unavailable` pendant ce temps.
*   **Accès Direct3D depuis C#** : bibliothèque Vortice.Windows (MIT).
*   **Interface WPF** :
    *   icône de notification par H.NotifyIcon.Wpf (MIT), dont l'aspect suit
        l'état (neutre, écran diffusé, caméra, image, indisponible) ;
    *   un seul menu : « Ma caméra », « Mon écran ▸ moniteur 1…n », « Image ▸
        neutre / choisir… », « Arrêter », « État… », « Réglages… »,
        « Quitter » ;
    *   aperçu : une petite fenêtre qui affiche l'image publiée dans l'anneau
        (ce que voient les autres), rafraîchie 5 fois par seconde ;
    *   écran « État » : source active, images par seconde réelles, nombre de
        lecteurs, dernière erreur, version du protocole lue dans l'en-tête,
        bouton « Exporter le diagnostic » ;
    *   conseil affiché à la première diffusion de l'écran, et quand l'écran
        diffusé est le seul moniteur : mettre Teams sur un autre écran pour
        éviter la réunion imbriquée dans le flux ;
    *   messages d'erreur en français : ce qui s'est passé, ce que voient les
        autres, quoi faire.
*   **Raccourci global** : `RegisterHotKey` (par défaut Ctrl+Alt+Maj+S,
    réglable). Si la combinaison est déjà prise, l'application le dit et
    propose d'en choisir une autre.
*   **Démarrage** : pas de démarrage automatique ; l'utilisateur lance
    l'application depuis le menu Démarrer. Une seule instance par session
    (mutex nommé `Local\ShareMyDesktop.App`) ; un second lancement ouvre le
    menu de l'instance existante.
*   **Réglages** : `%LOCALAPPDATA%\ShareMyDesktop\settings.json`, avec un numéro
    de version. Fichier corrompu ou moniteur mémorisé disparu : retour aux
    valeurs par défaut, noté dans le journal. Les réglages ne mémorisent jamais
    la source active.
*   **Journal de l'application** : fichiers dans
    `%LOCALAPPDATA%\ShareMyDesktop\logs\`, rotation à 5 Mo, 5 fichiers gardés,
    écrits par un petit fournisseur de `Microsoft.Extensions.Logging` sans
    dépendance tierce.
*   **Export du diagnostic** : une archive ZIP sur le Bureau avec les versions
    (application, filtre, protocole), le build de Windows, les moniteurs, les
    caméras vues par DirectShow, la présence de l'enregistrement du filtre dans
    le registre, l'état de l'en-tête et de la table des lecteurs, les réglages
    et les journaux. Aucune capture d'écran, rien d'envoyé sur le réseau.

### Installation

*   **Format** : un MSI (WiX v5), installé pour toute la machine, x64, dans
    `C:\Program Files\ShareMyDesktop\`. MSIX est écarté : il ne permet pas
    d'enregistrer un filtre DirectShow visible par les autres applications.
*   **Conditions** : Windows x64, build 18362 ou plus.
*   **Enregistrement du filtre** : action personnalisée différée et élevée qui
    appelle `DllRegisterServer` du filtre (enregistrement COM et inscription
    dans la catégorie des périphériques d'entrée vidéo) ; `DllUnregisterServer`
    à la désinstallation et en cas d'annulation.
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
*   Le budget processeur et GPU (G9) est fixé après la mesure sur le portable
    le plus modeste, prévue au jalon 2 : écran 4K et 1080p diffusé à
    24 i/s, écran immobile et écran animé, avec et sans Teams en réunion.
    Si la mesure dépasse le budget, les leviers sont, dans l'ordre : baisser à
    20 i/s, faire la conversion NV12 sur le GPU (alternative N, écartée pour
    l'instant).

## Alternatives Considered

Les alternatives A à K viennent de l'idéation (`concepts_brief.md`). Les
alternatives L à R ont été examinées pendant la rédaction de ce document.

### Alternative A : OBS Studio et sa caméra virtuelle, même préconfiguré

*   **Pros** : existe, gratuit, testé avec succès sur les postes de
    l'entreprise ; aucune ligne de code à écrire.
*   **Cons** : installation et configuration (scènes, sources) trop compliquées
    pour des collègues non spécialistes ; aucune règle « image neutre par
    défaut » ni arrêt par raccourci prévu pour ce cas d'usage.
*   **Reason for Rejection** : Rejected by author: trop compliqué à installer
    et à configurer pour les collègues, même en version portable préconfigurée.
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
    Foundation ; DirectShow est prouvé et couvre aussi Windows 10. Media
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
    simultanéité ; un moniteur entier suffit en version 1.

### Alternative L : Softcam utilisé tel quel

*   **Pros** : presque aucun code natif ; bibliothèque MIT déjà utilisée avec
    Teams.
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
    filtre déjà éprouvé avec Teams.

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

## Future Improvements

*   **Composant Media Foundation** : lire le même anneau depuis une caméra
    virtuelle Media Foundation (Windows 11), pour sortir le composant du
    processus de Teams et être vu par les applications Media Foundation.
*   **Conversion NV12 sur le GPU** : si la mesure de charge le demande.
*   **Capture d'une fenêtre ou d'une zone**.
*   **Démarrage avec Windows en option**, si la friction du lancement manuel
    se confirme à l'usage.

--------------------------------------------------------------------------------

## Detailed Implementation Plan

Conventions : le code, les identifiants, les commentaires et les journaux sont
en anglais. L'interface et la documentation utilisateur sont en français. Tous
les chemins sont relatifs à la racine du dépôt.

### Ordre de réalisation (jalons)

1.  **Jalon 1 — Preuve de bout en bout.** Contrat (`smd_protocol.h` et copie
    C#), fork du filtre avec lecture de l'anneau et image neutre, écriture d'une
    mire animée depuis une console C# de test. Critère : la caméra
    « ShareMyDesktop » affiche la mire dans le nouveau Teams, dans Teams web
    sous Edge et Chrome, sous Windows 11 et Windows 10 22H2 ; l'image neutre
    apparaît moins de 500 ms après l'arrêt de la console.
2.  **Jalon 2 — Mesure de charge.** `ScreenSource`, `GpuScaler`,
    `Nv12Converter` branchés sur la console. Mesure sur le portable le plus
    modeste (protocole décrit dans le plan de vérification). Le budget G9 est
    inscrit dans ce document avant de continuer.
3.  **Jalon 3 — Machine à états et sources.** `BroadcastController`,
    `CameraSource`, `ImageSource`, `SessionWatcher`.
4.  **Jalon 4 — Interface WPF.** Icône, menu, raccourci, aperçu, « État »,
    réglages.
5.  **Jalon 5 — Diagnostic.** Journaux, export.
6.  **Jalon 6 — Installateur.** MSI signé, installation et désinstallation
    sur les deux versions de Windows.

### Target Files to Create/Modify

Le projet est vide aujourd'hui (seul `concepts_brief.md` existe) : tous les
fichiers sont à créer.

#### Racine du dépôt

##### 1. `ShareMyDesktop.sln` (Create)

*   **Type / Scope** : solution Visual Studio (2022 ou plus récent, charges de
    travail « Développement Desktop C++ » et « .NET »).
*   **Proposed Changes** : regroupe tous les projets C# et C++ en plate-forme
    x64 uniquement, configurations Debug et Release. Construit par MSBuild
    (le projet C++ ne se construit pas avec `dotnet build`).

##### 2. `Directory.Build.props` (Create)

*   **Type / Scope** : configuration de build commune aux projets C#.
*   **Proposed Changes** : `Platform` x64, `Nullable` activé,
    `TreatWarningsAsErrors`, `AnalysisLevel` latest, numéro de version unique
    (`1.0.0`) repris par le filtre et le MSI.

##### 3. `global.json` (Create)

*   **Type / Scope** : version du SDK .NET.
*   **Proposed Changes** : fixe le SDK .NET 10 (bande de fonctionnalités
    actuelle, `rollForward: latestFeature`).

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
    forkée et identifiant de commit), Vortice.Windows, H.NotifyIcon.Wpf,
    DirectShow BaseClasses (si incluses par Softcam, avec leur licence
    d'origine). Livré aussi dans le dossier d'installation.

#### Documentation

##### 7. `docs/protocol.md` (Create)

*   **Type / Scope** : spécification du contrat v1 (anglais).
*   **Proposed Changes** : nom de l'objet, disposition exacte de l'en-tête
    (champ, type, position, taille), table des lecteurs, algorithme d'écriture
    et de lecture (seqlock), seuils (500 ms, 2 s), règles de version majeure et
    mineure. C'est la référence d'un futur composant Media Foundation.

##### 8. `docs/user-guide.md` (Create)

*   **Type / Scope** : guide utilisateur (français).
*   **Proposed Changes** : installation, choix de la caméra dans Teams,
    utilisation du menu et du raccourci, conseils (désactiver « Mettre ma vidéo
    en miroir », mettre Teams sur un autre écran que celui diffusé), sens de la
    bordure jaune, que faire si la caméra n'apparaît pas ou affiche « en pause »,
    comment exporter et envoyer le diagnostic.

##### 9. `docs/designs/sharemydesktop.md` (Create)

*   **Type / Scope** : ce document de conception, version finale.
*   **Proposed Changes** : copie de `design_draft.md` une fois approuvé.

#### Ressources graphiques

##### 10. `assets/neutral.png` (Create)

*   **Type / Scope** : image neutre, 1280×720.
*   **Proposed Changes** : fond uni sombre, logo, texte « ShareMyDesktop —
    diffusion en pause ». Source unique de l'image neutre de l'application et
    du filtre.

##### 11. `assets/unavailable.png` (Create)

*   **Type / Scope** : image « source indisponible », 1280×720.
*   **Proposed Changes** : texte « Source indisponible », sans raison. Utilisée
    seulement pour la perte du périphérique graphique et pour une webcam perdue
    ou occupée ; moniteur perdu, verrouillage et invite UAC montrent l'image
    neutre.

##### 12. `assets/icons/app.ico`, `tray-neutral.ico`, `tray-screen.ico`, `tray-camera.ico`, `tray-image.ico`, `tray-unavailable.ico` (Create)

*   **Type / Scope** : icônes (16, 20, 24, 32 px).
*   **Proposed Changes** : `tray-screen` se distingue nettement (point rouge)
    pour signaler la diffusion de l'écran.

#### Contrat partagé

##### 13. `src/protocol/smd_protocol.h` (Create)

*   **Type / Scope** : en-tête C, définition unique du contrat v1.
*   **Proposed Changes** : constantes (`SMD_MAGIC`, `SMD_PROTOCOL_MAJOR = 1`,
    `SMD_PROTOCOL_MINOR = 0`, `SMD_WIDTH = 1280`, `SMD_HEIGHT = 720`,
    `SMD_FRAME_RATE = 24`, `SMD_SLOT_COUNT = 3`, `SMD_READER_COUNT = 16`,
    `SMD_STALE_MS = 500`, `SMD_READER_EXPIRY_MS = 2000`, nom de l'objet
    `Local\ShareMyDesktop.Frames.v1`), énumération `SmdContentKind`, structures
    `SmdHeader`, `SmdSlotInfo`, `SmdReaderSlot` alignées, `static_assert` sur
    les tailles et positions. Taille d'une image NV12 : 1280 × 720 × 3 / 2.

#### Filtre caméra (fork de Softcam)

Les noms de fichiers d'origine sont ceux du dépôt Softcam (`tshino/softcam`)
au moment du fork ; l'identifiant de commit est noté dans
`THIRD_PARTY_NOTICES.md`.

##### 14. `src/ShareMyDesktop.Camera/ShareMyDesktop.Camera.vcxproj` (Create)

*   **Type / Scope** : projet C++ (DLL x64).
*   **Proposed Changes** : C++20, `/W4 /WX`, `/analyze` en Release, CRT
    statique (aucune dépendance à installer dans le processus de Teams),
    inclut `src/protocol/`, génère `ShareMyDesktop.Camera.dll`. Étape de
    build qui appelle `tools/NeutralFrameGen` pour produire
    `neutral_nv12.bin` à partir de `assets/neutral.png`.

##### 15. `src/ShareMyDesktop.Camera/baseclasses/*` (Create, copie de Softcam)

*   **Type / Scope** : DirectShow BaseClasses incluses dans Softcam.
*   **Proposed Changes** : copiées sans modification, avec leur licence.

##### 16. `src/ShareMyDesktop.Camera/DShowSoftcam.cpp` / `.h` (Create, copie modifiée de Softcam)

*   **Type / Scope** : filtre source DirectShow et sa broche de sortie.
*   **Proposed Changes** :
    *   un seul type de média proposé : `MEDIASUBTYPE_NV12`, 1280×720,
        `AvgTimePerFrame` = 1/24 s ; `GetMediaType` et `CheckMediaType`
        refusent tout le reste ; `IAMStreamConfig` renvoie ce seul format ;
    *   `FillBuffer` demande l'image à `FrameRingReader` ; si elle est
        périmée ou absente, copie `NeutralFrame` ; horodate l'échantillon avec
        sa propre horloge à cadence fixe ;
    *   suppression de tout appel à l'API d'émission de Softcam et de la
        conversion RGB24 ;
    *   aucune exception ne sort des méthodes COM (blocs `try`/`catch` qui
        renvoient `E_FAIL` et écrivent dans le journal).

##### 17. `src/ShareMyDesktop.Camera/softcam.cpp`, `softcam.h`, `FrameBuffer.cpp`, `FrameBuffer.h`, `Watchdog.cpp`, `Watchdog.h` (Delete après copie)

*   **Type / Scope** : API d'émission et protocole de Softcam.
*   **Proposed Changes** : non repris : remplacés par notre protocole
    (`FrameRingReader`) et par l'écriture C#.

##### 18. `src/ShareMyDesktop.Camera/CameraIds.h` (Create)

*   **Type / Scope** : identité du filtre.
*   **Proposed Changes** : CLSID constant (GUID généré une fois et jamais
    modifié), nom affiché `L"ShareMyDesktop"`. Commentaire qui interdit de les
    changer (Teams mémorise la caméra).

##### 19. `src/ShareMyDesktop.Camera/FrameRingReader.cpp` / `.h` (Create)

*   **Type / Scope** : lecture de l'anneau.
*   **Proposed Changes** :
    *   `bool TryOpen()` : ouvre `Local\ShareMyDesktop.Frames.v1` en lecture et
        écriture (la table des lecteurs est écrite), vérifie `magic`,
        `protocolMajor`, `headerSize`, dimensions et format ; nouvel essai au
        plus une fois par seconde ;
    *   `ReadResult ReadLatest(uint8_t* dst)` : renvoie `Fresh`, `Stale`,
        `NotConnected` ou `IncompatibleVersion` ; copie avec contrôle seqlock
        (au plus 2 essais, puis tampon précédent) ;
    *   réservation d'une case de lecteur (`InterlockedCompareExchange` sur
        `processId`), mise à jour de `lastReadQpc` à chaque lecture,
        libération à la destruction du filtre.

##### 20. `src/ShareMyDesktop.Camera/NeutralFrame.cpp` / `.h` et `neutral_nv12.bin` (Create)

*   **Type / Scope** : image neutre intégrée.
*   **Proposed Changes** : la ressource binaire NV12 est chargée une fois
    (`FindResource`/`LoadResource`) ; si le chargement échoue, une image
    gris foncé uni est produite en mémoire (jamais de sortie vide).
    `neutral_nv12.bin` est généré au build et n'est pas versionné.

##### 21. `src/ShareMyDesktop.Camera/CameraLog.cpp` / `.h` (Create)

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
*   **Proposed Changes** : `neutral_nv12.bin` et informations de version
    (`1.0.0`, nom du produit).

##### 24. `src/ShareMyDesktop.Camera/LICENSE-softcam.txt` (Create)

*   **Type / Scope** : licence.
*   **Proposed Changes** : texte de licence MIT de Softcam conservé.

#### Outil de build

##### 25. `tools/NeutralFrameGen/NeutralFrameGen.csproj` et `Program.cs` (Create)

*   **Type / Scope** : console C# lancée au build.
*   **Proposed Changes** : lit un PNG 1280×720, le convertit en NV12 avec le
    même `Nv12Converter` que l'application (référence au projet Core), écrit
    le fichier binaire. Garantit que le filtre et l'application montrent la
    même image neutre.

#### Bibliothèque C# `ShareMyDesktop.Core`

##### 26. `src/ShareMyDesktop.Core/ShareMyDesktop.Core.csproj` (Create)

*   **Type / Scope** : bibliothèque C#.
*   **Proposed Changes** : `net10.0-windows10.0.19041.0`,
    `SupportedOSPlatformVersion` 10.0.18362.0, `AllowUnsafeBlocks` (copies
    vers la mémoire partagée), dépendances `Vortice.Direct3D11`,
    `Vortice.DXGI`, `Microsoft.Extensions.Logging.Abstractions`. Sans
    dépendance WPF.

##### 27. `src/ShareMyDesktop.Core/Protocol/FrameRingLayout.cs` (Create)

*   **Type / Scope** : copie C# du contrat.
*   **Proposed Changes** : structures `[StructLayout(LayoutKind.Explicit)]`
    identiques à `smd_protocol.h`, mêmes constantes.

##### 28. `src/ShareMyDesktop.Core/Protocol/FrameRingWriter.cs` (Create)

*   **Type / Scope** : écriture de l'anneau.
*   **Proposed Changes** :
    *   crée la mémoire avec `MemoryMappedFile.CreateNew` (nom `Local\...`),
        initialise l'en-tête ; si l'objet existe déjà (instance fantôme),
        échoue avec une erreur claire ;
    *   `Span<byte> BeginFrame()` renvoie le tampon libre (seqlock impair) ;
        `void Publish(SmdContentKind kind)` horodate, remet le seqlock pair,
        publie `latestSequence` (`Volatile.Write`) ;
    *   `void Heartbeat()` met à jour `writerHeartbeatQpc` ;
    *   `int CountActiveReaders()` lit la table (cases de moins de 2 s).

##### 29. `src/ShareMyDesktop.Core/Protocol/QpcClock.cs` et `IClock.cs` (Create)

*   **Type / Scope** : horloge.
*   **Proposed Changes** : `IClock.NowQpc` et conversion en millisecondes ;
    implémentation par `Stopwatch.GetTimestamp()` (même compteur que
    `QueryPerformanceCounter` côté C++). Une horloge factice sert aux tests.

##### 30. `src/ShareMyDesktop.Core/State/BroadcastState.cs`, `BroadcastEvent.cs`, `BroadcastController.cs` (Create)

*   **Type / Scope** : machine à états.
*   **Proposed Changes** :
    *   états `Neutral`, `Screen(MonitorId)`, `Camera`, `Image(path)`,
        `Unavailable(UnavailableReason)` ; raisons `SessionLocked`,
        `SecureDesktop`, `MonitorLost`, `GpuDeviceLost`, `CameraLost`,
        `CameraBusy`, `CaptureFailed` ;
    *   événements : `SelectScreen`, `SelectCamera`, `SelectImage`, `Stop`,
        `SessionLocked`, `SessionUnlocked`, `SecureDesktopEntered`,
        `SecureDesktopLeft`, `SourceFailed(reason)`, `SourceStarted`,
        `ReadersChanged(count)` ;
    *   transitions décrites dans le plan technique ; une table
        état × événement est écrite en commentaire et testée case par case ;
    *   sortie : la source à activer et l'image statique à publier ;
        `IsScreenBroadcasting` n'est vrai qu'après `SourceStarted` en état
        `Screen` ;
    *   un seul fil d'exécution traite les événements (file d'attente), pour
        qu'un « Stop » ne soit jamais doublé par une sélection concurrente.

##### 31. `src/ShareMyDesktop.Core/Sources/IFrameSource.cs` (Create)

*   **Type / Scope** : interface des sources.
*   **Proposed Changes** : `Task StartAsync(CancellationToken)`, `Task
    StopAsync()`, `bool TryGetLatest(out ID3D11Texture2D texture, out long
    sequence)`, événement `Failed(UnavailableReason)`.

##### 32. `src/ShareMyDesktop.Core/Sources/ScreenSource.cs` (Create)

*   **Type / Scope** : capture d'un moniteur.
*   **Proposed Changes** : `GraphicsCaptureItem` créé par
    `IGraphicsCaptureItemInterop.CreateForMonitor` ;
    `Direct3D11CaptureFramePool.CreateFreeThreaded` (BGRA8, 2 tampons) ;
    `IsCursorCaptureEnabled = true` si l'API existe (sinon comportement par
    défaut, qui capture le pointeur) ; bordure laissée par défaut ;
    `GraphicsCaptureItem.Closed` → `Failed(MonitorLost)` ; recréation du pool
    si la taille du moniteur change.

##### 33. `src/ShareMyDesktop.Core/Sources/CameraSource.cs` (Create)

*   **Type / Scope** : relais de la webcam.
*   **Proposed Changes** : `MediaCapture` avec `SharingMode = SharedReadOnly`,
    `StreamingCaptureMode = Video`, `MemoryPreference = Cpu` ;
    `MediaFrameReader` en `Bgra8` ; chaque image est envoyée dans une texture
    GPU réutilisée. Accès refusé ou caméra occupée → `Failed(CameraBusy)` ;
    caméra retirée → `Failed(CameraLost)`. La webcam est fermée par
    `StopAsync`.

##### 34. `src/ShareMyDesktop.Core/Sources/ImageSource.cs` (Create)

*   **Type / Scope** : image fixe.
*   **Proposed Changes** : décodage WIC une fois ; refus des images de plus de
    8192 px de côté ou de plus de 50 Mo ; mise à l'échelle et conversion une
    fois, résultat NV12 gardé en cache. N'utilise pas le GPU après le
    chargement.

##### 35. `src/ShareMyDesktop.Core/Sources/MonitorEnumerator.cs` et `CameraEnumerator.cs` (Create)

*   **Type / Scope** : listes pour le menu.
*   **Proposed Changes** : moniteurs par `EnumDisplayMonitors` (nom lisible,
    résolution, principal ou non) ; webcams par
    `DeviceInformation.FindAllAsync(VideoCapture)`, en excluant
    « ShareMyDesktop ». Notification de changement (branchement d'écran ou de
    webcam).

##### 36. `src/ShareMyDesktop.Core/Pipeline/GpuDevice.cs` (Create)

*   **Type / Scope** : appareil Direct3D 11.
*   **Proposed Changes** : création avec support BGRA et vidéo ; détection de
    `DXGI_ERROR_DEVICE_REMOVED` / `RESET` ; recréation et notification des
    sources.

##### 37. `src/ShareMyDesktop.Core/Pipeline/LetterboxCalculator.cs` (Create)

*   **Type / Scope** : calcul pur.
*   **Proposed Changes** : à partir de la taille source, renvoie le rectangle
    de destination dans 1280×720 (rapport d'aspect conservé, centré, jamais
    rogné).

##### 38. `src/ShareMyDesktop.Core/Pipeline/GpuScaler.cs` (Create)

*   **Type / Scope** : mise à l'échelle.
*   **Proposed Changes** : `ID3D11VideoProcessor` BGRA → BGRA 1280×720, fond
    noir, rectangle de `LetterboxCalculator` ; copie vers une texture de
    lecture (`Staging`) ; `Map` et remise du pointeur au convertisseur.

##### 39. `src/ShareMyDesktop.Core/Pipeline/Nv12Converter.cs` (Create)

*   **Type / Scope** : conversion de couleur.
*   **Proposed Changes** : BGRA → NV12, BT.709 plage limitée, chroma moyennée
    sur 2×2 ; vectorisée (`Vector128`/`Vector256`), avec un chemin scalaire de
    référence utilisé par les tests ; écrit directement dans le `Span<byte>` du
    tampon de l'anneau.

##### 40. `src/ShareMyDesktop.Core/Pipeline/StaticFrames.cs` (Create)

*   **Type / Scope** : images neutre et « indisponible ».
*   **Proposed Changes** : charge `neutral.png` et `unavailable.png`
    (ressources intégrées) et convertit chacune une fois en NV12. Aucun texte
    de raison n'est ajouté au flux. `GetFrameFor(BroadcastState)` renvoie
    l'image neutre pour `Neutral` et pour `Unavailable` avec les raisons
    `SessionLocked`, `SecureDesktop` et `MonitorLost`, et l'image « source
    indisponible » pour les autres raisons.

##### 41. `src/ShareMyDesktop.Core/Pipeline/FramePipeline.cs` (Create)

*   **Type / Scope** : boucle de production.
*   **Proposed Changes** : fil dédié cadencé à 24 i/s (minuterie haute
    résolution) ; à chaque tour : battement, puis si la source active a une
    nouvelle texture → échelle, conversion, publication ; sinon republication
    de la dernière image convertie ; sans source → image statique de l'état.
    Mesure les images par seconde réelles et le temps par étape (exposés à
    l'écran « État » et au journal toutes les 60 s).

##### 42. `src/ShareMyDesktop.Core/System/SessionWatcher.cs` (Create)

*   **Type / Scope** : événements du système.
*   **Proposed Changes** : `WTSRegisterSessionNotification` (verrouillage,
    déverrouillage, déconnexion), `SetWinEventHook(EVENT_SYSTEM_DESKTOPSWITCH)`
    (bureau sécurisé de l'UAC), changements d'affichage ; traduit en
    `BroadcastEvent`. Une fenêtre de messages cachée sert de récepteur.

##### 43. `src/ShareMyDesktop.Core/System/SingleInstance.cs` (Create)

*   **Type / Scope** : instance unique.
*   **Proposed Changes** : mutex `Local\ShareMyDesktop.App` ; si déjà pris,
    signale l'instance existante par un événement nommé
    (`Local\ShareMyDesktop.Activate`) et se ferme.

##### 44. `src/ShareMyDesktop.Core/Settings/AppSettings.cs` et `SettingsStore.cs` (Create)

*   **Type / Scope** : réglages.
*   **Proposed Changes** : `version`, `hotkey`, `chosenImagePath`,
    `lastMonitorDeviceName` (pré-sélection du menu seulement),
    `firstScreenTipShown`, `logLevel` ; JSON par `System.Text.Json` (génération
    de source) ; fichier illisible ou version inconnue → valeurs par défaut
    et journal ; écriture atomique (fichier temporaire puis remplacement). La
    source active n'est jamais enregistrée.

##### 45. `src/ShareMyDesktop.Core/Diagnostics/FileLoggerProvider.cs` (Create)

*   **Type / Scope** : journal de l'application.
*   **Proposed Changes** : fournisseur `ILoggerProvider` ; fichiers
    `app-AAAAMMJJ.log`, rotation à 5 Mo, 5 fichiers gardés ; écriture
    asynchrone par file d'attente.

##### 46. `src/ShareMyDesktop.Core/Diagnostics/DiagnosticExporter.cs` (Create)

*   **Type / Scope** : export du diagnostic.
*   **Proposed Changes** : ZIP
    `ShareMyDesktop-diagnostic-AAAAMMJJ-HHMMSS.zip` sur le Bureau, contenant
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

#### Application WPF `ShareMyDesktop.App`

##### 48. `src/ShareMyDesktop.App/ShareMyDesktop.App.csproj` (Create)

*   **Type / Scope** : application WPF.
*   **Proposed Changes** : même cible que Core, `UseWPF`, publication
    autonome x64 (`SelfContained`, sans découpage), dépendance
    `H.NotifyIcon.Wpf`, icône `app.ico`, ressources `neutral.png` et
    `unavailable.png`.

##### 49. `src/ShareMyDesktop.App/app.manifest` (Create)

*   **Type / Scope** : manifeste.
*   **Proposed Changes** : `PerMonitorV2`, `asInvoker` (aucune élévation),
    systèmes pris en charge Windows 10 et 11.

##### 50. `src/ShareMyDesktop.App/App.xaml` / `App.xaml.cs` (Create)

*   **Type / Scope** : démarrage.
*   **Proposed Changes** : instance unique ; création du journal, des
    réglages, de l'anneau, du pipeline, de la machine à états en `Neutral` ;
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
*   **Proposed Changes** : `RegisterHotKey` sur une fenêtre cachée ; par
    défaut Ctrl+Alt+Maj+S → `Stop` ; échec d'enregistrement signalé avec
    proposition d'une autre combinaison.

##### 53. `src/ShareMyDesktop.App/Views/PreviewWindow.xaml` / `.cs` (Create)

*   **Type / Scope** : aperçu.
*   **Proposed Changes** : petite fenêtre redimensionnable, toujours au premier
    plan en option ; affiche l'image publiée (NV12 → BGRA réduit) 5 fois par
    seconde dans un `WriteableBitmap`.

##### 54. `src/ShareMyDesktop.App/Views/StatusWindow.xaml` / `.cs` (Create)

*   **Type / Scope** : écran « État ».
*   **Proposed Changes** : source active, images par seconde réelles, nombre de
    lecteurs, dernière erreur avec explication et action conseillée, version du
    protocole, état de l'enregistrement du filtre ; bouton « Exporter le
    diagnostic » qui ouvre l'Explorateur sur le fichier produit.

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

##### 57. `src/ShareMyDesktop.App/Resources/Strings.resx` (Create)

*   **Type / Scope** : textes de l'interface (français).
*   **Proposed Changes** : tous les libellés, infobulles et messages
    d'erreur (ce qui s'est passé, ce que voient les autres, quoi faire).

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
    publiées de l'application et du filtre, signature après build
    (`signtool`, certificat passé en paramètre).

##### 60. `installer/Package.wxs` (Create)

*   **Type / Scope** : définition du paquet.
*   **Proposed Changes** :
    *   `UpgradeCode` constant, `MajorUpgrade` (installer une nouvelle version
        remplace l'ancienne) ;
    *   condition de lancement : 64 bits et build Windows ≥ 18362 ;
    *   fichiers dans `ProgramFiles64Folder\ShareMyDesktop\` (application) et
        `...\camera\` (filtre) ; raccourci dans le menu Démarrer ;
    *   action différée élevée `regsvr32.exe /s` sur le filtre après copie,
        action inverse à la désinstallation et en cas d'annulation ;
    *   gestionnaire de redémarrage pour proposer de fermer Teams si la DLL est
        chargée.

#### Tests

##### 61. `tests/ShareMyDesktop.Core.Tests/ShareMyDesktop.Core.Tests.csproj` (Create)

*   **Type / Scope** : tests xUnit, couverture par coverlet.
*   **Proposed Changes** : référence Core ; copie de
    `ShareMyDesktop.Camera.dll` pour le test de disposition.

##### 62. `tests/ShareMyDesktop.Core.Tests/BroadcastControllerTests.cs` (Create)

*   **Type / Scope** : tests de la machine à états.
*   **Proposed Changes** : chaque case de la table état × événement ;
    démarrage toujours en `Neutral` ; `Stop` depuis chaque état ; verrouillage
    puis déverrouillage → `Neutral` (pas de reprise) ; lecteurs 1 → 0 en
    `Screen` → `Neutral` ; `IsScreenBroadcasting` faux avant `SourceStarted`.

##### 63. `tests/ShareMyDesktop.Core.Tests/FrameRingWriterTests.cs` (Create)

*   **Type / Scope** : tests du contrat côté écriture.
*   **Proposed Changes** : en-tête initialisé ; écriture jamais dans le tampon
    publié ; seqlock pair après publication ; battement mis à jour ; lecteurs
    expirés après 2 s (horloge factice) ; second `FrameRingWriter` du même nom
    refusé.

##### 64. `tests/ShareMyDesktop.Core.Tests/ProtocolLayoutTests.cs` (Create)

*   **Type / Scope** : cohérence C / C#.
*   **Proposed Changes** : appelle `SmdGetLayoutInfo` de la DLL du filtre et
    compare chaque taille et position à `FrameRingLayout`.

##### 65. `tests/ShareMyDesktop.Core.Tests/Nv12ConverterTests.cs`, `LetterboxCalculatorTests.cs`, `SettingsStoreTests.cs`, `DiagnosticExporterTests.cs` (Create)

*   **Type / Scope** : tests unitaires.
*   **Proposed Changes** :
    *   conversion : noir → Y 16 / UV 128, blanc → Y 235, couleurs primaires
        BT.709 ; chemin vectoriel identique au chemin scalaire sur des images
        aléatoires ;
    *   bandes noires : 16:9, 16:10, 21:9, 32:9, 4:3, portrait ; jamais de
        rognage ;
    *   réglages : fichier corrompu, version inconnue, moniteur disparu ;
        écriture atomique ;
    *   diagnostic : l'archive ne contient aucun fichier image et contient
        tous les éléments attendus.

##### 66. `tests/ShareMyDesktop.Camera.Tests/ShareMyDesktop.Camera.Tests.vcxproj` et `FrameRingReaderTests.cpp`, `MediaTypeTests.cpp` (Create)

*   **Type / Scope** : tests C++ (GoogleTest, paquet NuGet de Microsoft).
*   **Proposed Changes** :
    *   anneau créé par le test : image fraîche lue ; battement de plus de
        500 ms → `Stale` ; objet absent → `NotConnected` ; version majeure
        différente → `IncompatibleVersion` ; version mineure supérieure et
        `headerSize` plus grand → lecture normale ; écriture concurrente
        simulée → jamais d'image déchirée ;
    *   case de lecteur réservée puis libérée ; table pleine → lecture sans
        case, sans erreur ;
    *   filtre : un seul type de média NV12 1280×720 ; tout autre type
        refusé ; image neutre servie sans anneau.

### Verification Plan

*   **Compilation/Build** : `msbuild ShareMyDesktop.sln /p:Configuration=Release
    /p:Platform=x64` (Visual Studio 2022 ou plus récent), puis `dotnet publish
    src/ShareMyDesktop.App -c Release -r win-x64 --self-contained` et build du
    MSI.
*   **Unit Tests** : `dotnet test tests/ShareMyDesktop.Core.Tests` ;
    `vstest.console x64\Release\ShareMyDesktop.Camera.Tests.dll`.
*   **Static Analysis & Linting** : avertissements traités comme erreurs en C#
    (analyseurs .NET) et en C++ (`/W4 /WX`, `/analyze`) ; `dotnet format
    --verify-no-changes`.
*   **Test Coverage Requirement** : 90 % des lignes et toutes les transitions
    pour `BroadcastController` ; 85 % des lignes pour `Protocol/` et
    `Nv12Converter`. Le reste (sources, GPU, interface) est couvert par les
    essais manuels.
*   **E2E/Integration (manuel, sur Windows 11 et Windows 10 22H2)** :
    *   jalon 1 : `TestPatternWriter` → caméra visible et mire animée dans le
        nouveau Teams, Teams web sous Edge et Chrome ; contrôle rapide possible
        avec `ffmpeg -f dshow -i video="ShareMyDesktop"` ; arrêt de la console
        → image neutre en moins de 500 ms ;
    *   jalon 2 : sur le portable le plus modeste (modèle de processeur et de
        GPU relevés), écran 1080p puis 4K, immobile puis animé (vidéo plein
        écran), pendant une réunion Teams réelle : charge processeur et GPU de
        ShareMyDesktop et de Teams, images par seconde réelles, temps par étape
        du pipeline. Le budget G9 est inscrit dans ce document ;
    *   parcours CUJ 1 à 5 sur les deux systèmes ; lisibilité à 2 puis 4 flux ;
    *   ruptures : raccourci depuis Teams au premier plan, application tuée
        par le Gestionnaire des tâches, moniteur débranché, verrouillage,
        invite UAC, mise à jour ou désactivation du pilote graphique, webcam
        débranchée, webcam déjà utilisée par Teams ; vérifier à chaque fois
        qu'aucune image figée de l'écran n'est envoyée ;
    *   installation, mise à jour avec Teams ouvert, désinstallation : aucune
        caméra fantôme dans Teams après désinstallation ; utilisation courante
        sans droits administrateur.

--------------------------------------------------------------------------------

<!-- Provenance: Indicates initial structural drafting via EGM. -->

*Drafted with EGM*
