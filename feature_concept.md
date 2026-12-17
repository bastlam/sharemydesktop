# Concept : ShareMyDesktop — webcam virtuelle de partage d'écran

* **Auteur :** Bastien Lamugniere
* **Date :** 2026-12-17
* **Statut :** hypothèse de travail soumise à la revue Goldfish (mode BRAINSTORM)

## Hypothèse de travail

Une application Windows en C#, installée une fois avec les droits administrateur, qui apparaît comme une webcam dans Microsoft Teams et dans toute application qui accepte une webcam. L'utilisateur choisit à tout moment la source diffusée : sa vraie webcam, un moniteur entier (pointeur de souris visible), ou une image choisie par l'utilisateur (image neutre par défaut). Il peut couper la capture d'écran à tout moment d'un clic. Un cadre visible seulement à l'écran (comme Teams) rappelle que l'écran est diffusé.

## Besoin exprimé par l'auteur

* Dans une réunion Teams, une seule personne peut partager son écran à la fois. Le but est que plusieurs personnes diffusent leur écran **en même temps**, chacune dans sa vignette vidéo.
* Cas d'usage : comparer des écrans ; formation à un logiciel, où chaque participant manipule et où le formateur voit où chacun en est.
* Utilisateurs : l'auteur et ses collègues de la même entreprise.
* Solution actuelle écartée : la caméra virtuelle d'OBS Studio, jugée trop compliquée (installation, configuration des scènes).

## Contraintes et décisions de l'auteur

* Systèmes : Windows 10 et Windows 11.
* Droits administrateur : on peut les obtenir temporairement pour l'installation.
* Langage : C#.
* Applications cibles : toute application de communication qui accepte une webcam (Teams en priorité).
* Qualité : 720p minimum acceptable ; pour une lecture précise, on peut revenir au partage d'écran classique de Teams.
* Capture : un moniteur entier ; s'il y en a plusieurs, l'utilisateur choisit lequel (comme dans le partage Teams). Pas de capture de fenêtre ni de zone.
* Pointeur de souris : visible dans le flux.
* Son : aucun.
* Bascule : à tout moment entre webcam, écran, image utilisateur ou image neutre ; arrêt immédiat de la capture d'écran possible.
* Rappel visuel : un cadre autour de l'écran partagé, comme Teams.
* Nombre de personnes diffusant en même temps : rarement plus de 4, le plus souvent 2.
* Miroir : pas d'effet miroir appliqué par l'application (l'auteur l'avait proposé pour compenser l'aperçu inversé de Teams ; écarté parce que Teams n'inverse que l'aperçu local, pas le flux envoyé ; l'utilisateur désactive « Mettre ma vidéo en miroir » dans Teams).
* Critère de réussite : l'application est vue et utilisable comme une simple webcam.

## État du projet

Projet neuf : aucun code existant dans le dépôt.
