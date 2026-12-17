# ShareMyDesktop — webcam virtuelle de partage d'écran

* **Author:** Bastien Lamugniere
* **Date:** 2026-12-17

## Overview

ShareMyDesktop est une petite application Windows 11 écrite en C#, avec un composant natif minimal. Elle apparaît comme une webcam dans Microsoft Teams et dans les autres applications de visio. L'utilisateur choisit ce qu'elle diffuse : sa vraie webcam, un de ses moniteurs (pointeur de souris visible) ou une image (une image neutre par défaut, ou une image choisie). Il peut couper la diffusion de l'écran à tout moment. Pendant la diffusion, la bordure jaune que Windows dessine autour de l'écran capturé lui rappelle que son écran est diffusé.

Le besoin vient d'une limite de Teams : une seule personne à la fois peut partager son écran dans une réunion. Avec une webcam virtuelle, 2 à 4 collègues peuvent diffuser leur écran **en même temps**, chacun dans sa vignette vidéo. Deux cas d'usage sont visés :

* **comparer** plusieurs écrans ;
* **former** à un logiciel : chaque participant manipule, et le formateur voit où chacun en est.

Les utilisateurs sont l'auteur et ses collègues de la même entreprise. La version 1 vise Windows 11, qui équipe l'essentiel du parc. Windows 10 viendra plus tard si le besoin apparaît. On peut obtenir temporairement les droits administrateur pour l'installation.

## Analysis

Revue faite par 7 relecteurs Goldfish en mode BRAINSTORM. Les 7 ont rendu un rapport. L'auteur a ensuite tranché les décisions ouvertes (voir la dernière section), et l'analyse ci-dessous en tient compte.

| Angle du relecteur | Statut |
| --- | --- |
| Contradicteur / YAGNI (`zoom_out`) | completed |
| Architecture, montée en charge et coût des ressources (`design_critic`) | completed |
| Observabilité et diagnostic (`codebase_details`) | completed |
| UX et ergonomie (`comprehension`) | completed |
| Compatibilité, installation et déploiement (`implementation_readiness`) | completed |
| Dette technique et maintenabilité (`structural`) | completed |
| Catalyseur inventif (`inventive_catalyst`) | completed |

Les relecteurs n'avaient pas d'accès Web. Les versions de Windows et le comportement de Teams cités ci-dessous viennent de leur connaissance. Ce qui est marqué **à vérifier** doit être confirmé par un test avant de s'engager.

### Architecture retenue : application C# et petit composant caméra natif

*Constat relevé par 6 relecteurs sur 7 ; décision de l'auteur : composant natif accepté, Windows 11 seul.*

Il n'existe pas d'API C# pour créer une caméra. Voici les voies qui existent :

| Voie | Windows 11 | Ce qu'elle demande | Statut |
| --- | --- | --- | --- |
| Caméra virtuelle Media Foundation (`MFCreateVirtualCamera`, build 22000 et +) | oui | source média COM native, exécutée par le service Frame Server de Windows, **hors** du processus de Teams | **retenue** |
| Filtre DirectShow (Softcam, AkVirtualCamera, OBS) | oui | DLL COM native chargée **dans** le processus de Teams ou du navigateur | repli si le prototype échoue ; base d'une future version Windows 10 |
| Pilote noyau (AVStream) | oui | signature de pilote | écartée |

Windows 11 seul rend la voie Media Foundation naturelle :

* c'est l'API officielle de Microsoft ;
* aucune DLL n'est chargée dans Teams, donc un défaut du composant ne fait pas planter Teams ;
* la caméra est exposée par Windows comme un périphérique ordinaire. Elle devrait donc être vue par les applications Media Foundation et DirectShow (**à vérifier** avec le nouveau Teams, Teams web et une seconde application).

L'architecture se fait en deux parties :

1. **Un composant caméra natif (C++) minimal**, dérivé de l'exemple « VirtualCamera » de Microsoft (Windows Classic Samples). Il ne fait que lire la dernière image dans une mémoire partagée et la donner au Frame Server.
2. **L'application C# (.NET 10)**, dans son propre processus. Elle capture l'écran ou la webcam, met l'image à l'échelle du format de sortie et la dépose dans la mémoire partagée (anneau de 2 ou 3 tampons et un événement), avec un numéro de version du protocole.

Le contrat entre les deux reste simple : « recevoir une image au format fixe, la servir ». Un composant DirectShow pourra le reprendre tel quel pour une future version Windows 10.

**Risques propres à cette voie (à vérifier lors du prototype) :**

* Le Frame Server tourne comme un service, sous un autre compte que l'utilisateur. La mémoire partagée doit donc être nommée et protégée pour que ce service puisse la lire, sans qu'un autre utilisateur de la machine le puisse.
* `MFCreateVirtualCamera` propose une caméra liée à la session (elle disparaît quand l'application se ferme) ou permanente (elle reste dans le système). La caméra liée à la session ne laisse aucune caméra fantôme. En revanche, Teams ne la voit que si ShareMyDesktop tourne déjà. Il faut aussi vérifier quels droits chaque mode demande à l'exécution.
* L'enregistrement COM de la source média se fait probablement pour toute la machine (droits administrateur à l'installation).

### 🔴 Blocker — Personne ne peut comprendre une panne

La panne la plus probable est muette : la caméra n'apparaît pas dans Teams, ou l'image est noire. Le composant caméra tourne dans le Frame Server, pas dans ShareMyDesktop. Les causes possibles sont nombreuses :

* enregistrement absent, autorisation caméra de Windows, stratégie d'entreprise, liste mise en cache par Teams ;
* mémoire partagée inaccessible au Frame Server ;
* moniteur débranché, écran verrouillé ou invite UAC (la capture renvoie du noir).

L'auteur, seul support, n'a pas accès aux postes. Il faut au minimum :

* un journal local dans les deux parties (application et composant caméra) ;
* un écran « État » qui montre la source active, les images par seconde réelles, la dernière erreur et si une application lit la caméra ;
* un bouton « Exporter le diagnostic » qui produit un fichier unique sans capture d'écran (versions, build Windows, moniteurs, caméras vues par Windows, journal) ;
* aucune télémétrie envoyée sur le réseau.

### 🟡 Major — La lisibilité en vignette n'est pas prouvée

Teams traite le flux comme une vidéo de visage. Il le compresse pour le mouvement et peut réduire la résolution selon la taille de la vignette et le réseau. Un écran 1440p ou 4K réduit en 720p perd le texte fin. À 2 à 4 diffuseurs, les vignettes sont grandes, et le besoin « voir où en est chacun » ne demande pas de lire chaque mot. Mais rien ne le prouve encore.

Critère de réussite proposé : « l'image suffit pour savoir où en est le participant ». Une cadence basse (15 i/s) est alors acceptable. Deux règles sont à fixer :

* **Rapport d'aspect :** un écran 16:10 ou ultra-large est conservé entier avec des bandes noires, jamais rogné.
* **Effet de récursion :** si Teams est affiché sur le moniteur partagé, les autres voient la réunion imbriquée dans le flux. Il faut un conseil d'usage (Teams sur un autre écran) et traiter explicitement le cas d'un poste à un seul écran.

### 🟡 Major — Arrêt immédiat et confidentialité : un flux sûr par conception

**Par défaut, le flux est l'image neutre.** L'écran n'est diffusé que tant qu'une condition explicite est vraie. Toute rupture fait retomber sur l'image neutre : clic sur Arrêter, raccourci clavier global, moniteur perdu, écran verrouillé, invite UAC, application qui plante, plus aucune application qui lit la caméra. Les conséquences concrètes :

* l'image neutre est imposée **au dernier étage** : le composant caméra la sert lui-même si l'application ne fournit plus d'image récente, ou si l'application est fermée ;
* l'application démarre toujours sur l'image neutre, jamais sur l'écran, même si l'écran était actif à la fermeture ;
* en cas d'échec de capture, on affiche une image « source indisponible », jamais une image figée (une image figée peut laisser voir une donnée sensible et fait croire que tout marche) ;
* l'indicateur « je diffuse » est calculé à partir de l'état réel de la capture, pas à partir du dernier clic.

### 🟡 Major — Une seule caméra stable, un seul format

La bascule de source ne doit jamais faire disparaître la caméra ni changer son format pour Teams, sinon Teams peut afficher du noir ou perdre la caméra. Il faut donc :

* un format de sortie fixe (par exemple 1280×720, NV12, 15 à 30 i/s), dans lequel chaque source est mise à l'échelle ;
* une interface commune `IFrameSource` pour les sources (webcam, écran, image) ;
* une machine à états unique, testable sans caméra ni interface ;
* un nom (« ShareMyDesktop ») et un identifiant (GUID) qui ne changent jamais d'une version à l'autre, car Teams mémorise la caméra choisie.

### 🟡 Major — Relais de la vraie webcam (gardé en version 1)

*Décision de l'auteur : garder le relais, contre l'avis du relecteur YAGNI.* Le coût et les risques restent réels et doivent être traités dans la conception :

* **Webcam occupée :** sous Windows 11, le Frame Server permet d'ouvrir une caméra en mode partagé (par exemple `MediaCapture` en lecture partagée). ShareMyDesktop ne doit donc pas bloquer la webcam pour les autres applications. **À vérifier** selon le pilote de la webcam.
* **Voyant allumé :** la webcam n'est ouverte que lorsque la source « Ma caméra » est active, et elle est libérée à la bascule. La bascule vers la caméra prend alors un court délai (à mesurer), mais le voyant ne ment jamais.
* **Charge :** décodage, mise à l'échelle et conversion vers le format fixe. On mesure le coût sur le poste le plus modeste.
* **Formats :** la webcam peut fournir du MJPEG, du YUY2 ou du NV12, dans une résolution différente. La source s'adapte au format fixe, jamais l'inverse.
* **Aucune webcam :** la source « Ma caméra » est grisée avec une explication, sans erreur bloquante.

### 🟢 Résolu — Le cadre de rappel est la bordure jaune native de Windows

*Décision de l'auteur : la bordure native suffit.* L'API de capture Windows.Graphics.Capture (celle qu'utilise Teams) dessine une bordure jaune autour de l'écran capturé, et cette bordure n'apparaît pas dans les images envoyées. On ne la désactive pas. Il n'y a donc aucun cadre à développer. Ce qu'il faut vérifier et accepter :

* son apparence n'est pas réglable (couleur, épaisseur) ;
* elle n'apparaît que pendant la capture réelle, ce qui en fait un indicateur honnête : elle disparaît quand la capture s'arrête ;
* il faut un second indicateur dans la zone de notification. La bordure ne se voit pas forcément quand un logiciel passe en plein écran, ni depuis un autre moniteur.

### 🟡 Major — Installation, signature, mise à jour, désinstallation

* **Droits :** une seule élévation (UAC) à l'installation, puis une utilisation courante sans droits administrateur. Installation dans `Program Files`, pas dans le profil utilisateur.
* **Signature :** sans signature, SmartScreen, Smart App Control ou l'antivirus de l'entreprise peuvent bloquer un composant qui ressemble à un outil d'espionnage d'écran. Il faut un certificat (de l'entreprise, ou déployé par la DSI) et l'accord préalable de l'informatique.
* **Format :** un MSI (WiX), installé pour toute la machine, permet d'enregistrer le composant COM et d'annuler une installation interrompue. MSIX est à évaluer pour la voie Media Foundation (**à vérifier**).
* **Runtime :** .NET 10 LTS autonome (.NET 8 n'est plus pris en charge depuis novembre 2026). Architectures : x64. ARM64 est exclu de la version 1, sauf si le parc en contient.
* **Mise à jour :** la DLL du composant caméra peut rester chargée par le Frame Server tant qu'une application lit la caméra. On sépare donc le composant (rarement modifié) de l'application (mise à jour libre), avec un protocole versionné et compatible dans les deux sens.
* **Désinstallation :** désenregistrer la caméra et le composant pour ne laisser aucune caméra fantôme dans Teams, et traiter les fichiers verrouillés (suppression au redémarrage).

### 🟡 Major — Interface de contrôle

En réunion, Teams occupe l'écran. Le contrôle tient dans une icône de la zone de notification et un raccourci clavier global d'arrêt :

* le menu propose « Ma caméra », « Mon écran ▸ moniteur », « Image » et « Arrêter » ;
* on ne doit jamais avoir à ouvrir plus d'un menu ;
* un petit aperçu montre ce que les autres voient ;
* les messages d'erreur (en français) disent ce qui s'est passé, ce que voient les autres et quoi faire.

### Contradictions et résultat final idéal

* **« Vu comme une webcam partout » contre « simple à faire en C# » :** résolue en isolant la seule partie qui dépend du système (le composant caméra) derrière un contrat simple, « recevoir une image au format fixe, la servir ». On n'écrit aucun pilote, et on part de l'exemple Microsoft.
* **« Plusieurs écrans simultanés » contre « Teams n'en partage qu'un » :** le contournement par la webcam est légitime, car aucune fonction native n'offre la simultanéité. En contrepartie, la netteté est perdue. L'idéal est une image toujours suffisante pour voir où en est chacun, sans réglage.
* **« Arrêt immédiat » contre « tampons du pipeline » :** résolue par l'image neutre par défaut, imposée au dernier étage.
* **« Écran fixe » contre « coût CPU » :** la capture moderne ne livre une image que si l'écran change. On répète la dernière image pour garder la cadence, donc un écran immobile ne coûte presque rien.
* **« Cadre de rappel » contre « cadre absent du flux » :** résolue sans code, par la bordure native de la capture.

### Nits

* Fichier de configuration JSON avec un numéro de version, et retour aux valeurs par défaut si le fichier est corrompu ou si le moniteur mémorisé a disparu.
* Une seule instance par session Windows (mutex nommé). Le bureau à distance est déclaré non pris en charge (**à vérifier**).
* Image choisie par l'utilisateur : décodée une seule fois, mise en cache au format de sortie, taille maximale à l'import.
* Interface en WPF ou WinForms (pas WinUI 3, qui ajoute une dépendance). Langue française, actions accessibles au clavier, démarrage avec Windows à trancher.
* Nommer un responsable de maintenance et fixer un critère d'arrêt (par exemple : Teams propose le partage simultané natif).

## Goals vs. Non-Goals

* **In-Scope Goals :**
  * Une caméra virtuelle Media Foundation nommée « ShareMyDesktop » sous Windows 11, visible dans Teams (priorité 1) et dans Teams web sous Edge ou Chrome (priorité 2).
  * Trois sources : la vraie webcam (relayée, ouverte seulement quand elle est active), un moniteur entier choisi dans une liste (pointeur visible) et une image (neutre par défaut, ou choisie par l'utilisateur).
  * Un format de sortie fixe (720p), avec des bandes noires si besoin.
  * L'image neutre par défaut et au démarrage. Le repli automatique sur l'image neutre en cas d'échec ou de fermeture de l'application.
  * L'arrêt immédiat de la capture par clic ou raccourci global.
  * La bordure jaune native comme rappel visuel, et un indicateur dans la zone de notification.
  * Une installation signée avec une seule élévation, une utilisation sans droits administrateur et une désinstallation propre.
  * Un journal local, un écran d'état et un export de diagnostic.
* **Out-of-Scope Non-Goals :**
  * Windows 10 en version 1 (le contrat entre l'application et la caméra permettra d'ajouter un composant DirectShow plus tard).
  * La capture d'une fenêtre ou d'une zone de l'écran.
  * Le son.
  * Un effet miroir appliqué par l'application.
  * Un cadre de rappel dessiné par l'application.
  * Le support garanti de « toute application » : les autres applications sont « au mieux », hors matrice de test.
  * Plusieurs caméras virtuelles sur un même poste.
  * La télémétrie réseau.
  * Le bureau à distance (**à vérifier**).
  * Un pilote noyau.
  * ARM64 et x86.
  * La lecture fine du texte : pour cela, on revient au partage d'écran classique de Teams.

## Alternatives Weighed

* **OBS Studio (caméra virtuelle), même préconfiguré** : rejeté par l'auteur, trop compliqué à installer et à configurer (scènes) pour ses collègues. La revue proposait un essai d'un OBS portable préconfiguré. L'auteur l'a refusé.
* **ManyCam, XSplit VCam** : produits commerciaux qui font la même chose. Non évalués (licence).
* **Windows 10 en version 1** : reporté par l'auteur. Windows 11 équipe l'essentiel du parc, et le support standard de Windows 10 a pris fin le 14 octobre 2025. Le soutenir imposerait un second composant caméra (DirectShow).
* **Filtre DirectShow (Softcam, AkVirtualCamera) pour Windows 11** : non retenu comme voie principale. La DLL serait chargée dans le processus de Teams, alors que la voie Media Foundation reste hors de Teams. Il reste le repli si le prototype montre que Teams ne voit pas la caméra Media Foundation.
* **Supprimer le relais de la vraie webcam (Teams sait changer de caméra)** : proposé par la revue, rejeté par l'auteur, qui veut pouvoir passer de la webcam à l'écran depuis ShareMyDesktop sans changer de caméra dans Teams.
* **Cadre de rappel maison (fenêtre transparente exclue de la capture)** : rejeté par l'auteur au profit de la bordure native, qui ne demande aucun code.
* **Effet miroir dans l'application** : proposé par l'auteur, puis rejeté. Teams ne retourne que l'aperçu local, le flux envoyé est déjà à l'endroit. Retourner l'image inverserait le texte pour les autres. On désactive plutôt « Mettre ma vidéo en miroir » dans Teams.
* **Pilote noyau (AVStream)** : rejeté par la revue. Il demande une signature de pilote et du code hors C#, sans rapport avec le besoin.
* **Caméra virtuelle entièrement en C# (composant COM managé)** : rejetée par la revue. Le runtime .NET serait chargé dans un processus système ou dans celui de Teams, ce qui est fragile et non pris en charge.
* **Capture GDI (BitBlt)** : rejetée par la revue, trop coûteuse en processeur à 720p ou 1080p. On retient Windows.Graphics.Capture.
* **Partage natif de Teams, « Prendre le contrôle », Assistance rapide** : rejetés, car ils ne montrent qu'un écran à la fois et le besoin est la simultanéité.
* **Capture d'une fenêtre ou d'une zone** : écartée par l'auteur pour la version 1. Un moniteur entier suffit, comme dans le partage Teams.

## Key Decisions & Staging for Next Steps

**Décisions prises pendant l'idéation :**

1. Cible : 2 à 4 diffuseurs simultanés, des collègues de la même entreprise, en formation ou en comparaison d'écrans.
2. Moniteur entier uniquement, pointeur visible, pas de son, pas de miroir dans l'application.
3. 720p minimum accepté. Pour la lecture fine, on revient au partage classique.
4. Droits administrateur acceptés pour l'installation uniquement.
5. Pas d'OBS : on développe ShareMyDesktop.
6. Windows 11 seul en version 1 ; Windows 10 plus tard si le besoin apparaît.
7. Un composant natif C++ minimal est accepté à côté de l'application C#. Voie retenue : caméra virtuelle Media Foundation, à partir de l'exemple Microsoft.
8. Le relais de la vraie webcam est gardé en version 1.
9. Le rappel visuel est la bordure jaune native de Windows.Graphics.Capture.

**Points à trancher dans `egm-draft` :**

1. La caméra est-elle liée à la session (elle n'existe que si l'application tourne) ou permanente ?
2. Le format de sortie exact (résolution, cadence) et le budget processeur sur le poste le plus modeste.
3. Le choix de l'interface : WPF ou WinForms, et le démarrage avec Windows.
4. Le format d'installation : MSI ou MSIX.

**Prérequis avant `egm-draft` (prototypes d'une journée) :**

1. Un prototype « image fixe » avec l'exemple Microsoft VirtualCamera, qui prouve que le nouveau Teams, Teams web et une seconde application voient la caméra sur un vrai poste d'entreprise sous Windows 11, et qu'elle est alimentée depuis un processus C# par mémoire partagée.
2. Un essai de lisibilité : un vrai écran diffusé dans une réunion à 2 puis à 4 flux.
3. L'accord de l'informatique de l'entreprise sur l'installation et la signature d'un composant caméra.
