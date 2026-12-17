# ShareMyDesktop — guide utilisateur

ShareMyDesktop ajoute à votre ordinateur une webcam nommée **ShareMyDesktop**. Dans Teams, elle peut
montrer votre écran, votre vraie webcam ou une image. Plusieurs collègues peuvent ainsi montrer leur écran
en même temps, chacun dans sa vignette.

ShareMyDesktop sert à **suivre** ce que font les autres, pas à **lire** le détail de leur écran : Teams réduit
la qualité des vidéos de webcam. Pour lire un texte fin, utilisez le partage d'écran classique de Teams.

## Installation

L'installation se fait une fois, avec les droits administrateur. Ensuite, l'usage courant n'en demande pas.
Lancez `ShareMyDesktop-<version>-x64.msi` : il installe l'application dans `C:\Program Files\ShareMyDesktop\` et
enregistre la caméra « ShareMyDesktop » auprès de Windows. La désinstallation (Paramètres > Applications) retire
la caméra : elle n'apparaît plus dans Teams. Si Teams est ouvert pendant une mise à jour ou une désinstallation,
Windows peut proposer de le fermer, ou demander un redémarrage.
Lancez **ShareMyDesktop** depuis le menu Démarrer : une icône apparaît dans la zone de notification.

**Épinglez l'icône** dans la barre des tâches (Paramètres > Personnalisation > Barre des tâches > Autres icônes
de la barre d'état système) : c'est elle qui vous dit si votre écran est diffusé.

## Dans Teams

1.  Paramètres > Appareils > Caméra : choisissez **ShareMyDesktop**.
2.  Désactivez **« Mettre ma vidéo en miroir »** (sinon votre aperçu est inversé ; les autres voient
    l'image à l'endroit de toute façon).
3.  Tant que vous n'avez rien choisi, la caméra montre l'image « ShareMyDesktop — diffusion en pause ».

## Le menu de l'icône

| Choix | Effet |
| --- | --- |
| Ma caméra | Relaie votre vraie webcam (grisé si le poste n'en a pas). Avec plusieurs webcams, un sous-menu permet de choisir laquelle ; le choix est retenu (en gras). |
| Mon écran ▸ Moniteur n | Diffuse ce moniteur entier, pointeur visible. |
| Image ▸ Image neutre / Choisir une image… | Montre l'image « en pause » ou une image de votre choix. |
| Arrêter | Revient immédiatement à l'image neutre. |
| Aperçu… | Montre ce que voient les autres. |
| État… | Explique ce qui se passe et permet d'exporter un diagnostic. |
| Réglages… | Raccourci d'arrêt, image choisie, dossier des journaux. |

**Raccourci d'arrêt d'urgence : Ctrl+Alt+Maj+S** (modifiable dans les réglages). Il fonctionne même quand
Teams a le focus.

## Savoir si votre écran est diffusé

* L'icône de la zone de notification devient **rouge** (●) pendant la diffusion de l'écran.
* Windows dessine une **bordure jaune** autour du moniteur capturé (elle peut ne pas se voir quand un
  logiciel est en plein écran).

## Conseils

* Placez Teams sur un autre écran que celui diffusé, sinon la réunion apparaît dans le flux.
* Activez le **mode Concentration** de Windows pendant la diffusion : les notifications (aperçus de
  courriels) s'afficheraient sinon à l'écran.
* Au démarrage, et après un verrouillage, une invite UAC, une mise en veille ou un écran débranché,
  ShareMyDesktop revient à l'image neutre. Il ne reprend **jamais** la diffusion tout seul : choisissez à
  nouveau votre écran.
* Si l'application est fermée ou plante, la caméra montre l'image neutre en moins d'une demi-seconde.

## Limites

* Contenus HDR : couleurs délavées possibles. Contenus protégés (vidéos avec DRM) : zones noires.
* Applications de visio 32 bits : la caméra n'y apparaît pas.
* Bureau à distance : non pris en charge.

## En cas de problème

* **La caméra n'apparaît pas dans Teams** : vérifiez Paramètres Windows > Confidentialité > Caméra (accès
  autorisé aux applications de bureau), puis quittez et relancez Teams.
* **Teams affiche « diffusion en pause »** : ShareMyDesktop n'est pas lancé ou aucune source n'est choisie.
  Lancez-le et choisissez une source dans le menu.
* **« Source indisponible »** : ouvrez **État…**, qui explique la cause et quoi faire.

Pour obtenir de l'aide : **État… > Exporter le diagnostic**, puis envoyez le fichier ZIP ouvert dans
l'Explorateur. Il contient les versions, les écrans, les caméras et les journaux, **sans aucune capture
d'écran** ; les noms de machine et d'utilisateur sont masqués. Rien n'est envoyé automatiquement.
