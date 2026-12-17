# Étape 6 : test de compréhension (Comprehension Test)

**Cible :** `docs/designs/sharemydesktop.md`. FeatureRange : lignes 1–702. DetailedRange : lignes 703–1357.
**Contexte :** aucun (le document est lu seul). **Standard :** aucun.

| Relecteur | Statut |
| --- | --- |
| `comprehension` | completed |

Bilan : 0 🔴 Blocker, 10 🟡 Major, 6 🟢 Nit.

---

## Paraphrase du relecteur (verbatim)

**What this proposes**
ShareMyDesktop est une application Windows (C#/.NET 10, WPF) accompagnée d'un filtre caméra DirectShow en C++, fork de Softcam. Le filtre apparaît comme la webcam « ShareMyDesktop » dans Teams. L'utilisateur choisit ce qu'elle diffuse : sa vraie webcam, un moniteur entier ou une image, par défaut l'image neutre. Ainsi, 2 à 4 collègues peuvent montrer leur écran en même temps, chacun dans sa vignette. C'est utile pour comparer ou pour former, mais la qualité sert à suivre ce que font les autres, pas à lire le détail. La conception vise avant tout la sûreté : retour à l'image neutre au moindre doute, arrêt par raccourci global, bordure jaune native, et un diagnostic exportable sans aucune capture d'écran.

**How the existing system works, per this document**
Rien n'existe : le dépôt est vide, sauf `concepts_brief.md` (l. 731). Le seul « existant » décrit est le comportement de Teams et le test réussi d'OBS. Teams affiche plusieurs vidéos de webcam en même temps mais un seul partage d'écran (l. 34-47). OBS Studio, avec sa caméra virtuelle DirectShow, fonctionne sur les postes de l'entreprise (l. 51, 163-166). Teams compresse un flux webcam comme un visage, donc le texte fin devient illisible. Le test a montré une lisibilité correcte à 2 puis 4 flux, à 20-24 i/s (l. 58-64).

> Note de l'Elephant : la paraphrase dit « lisibilité correcte à 2 puis 4 flux ». Le document dit le contraire pour le texte fin : on voit « où en est chaque participant », mais le texte n'est pas lisible (l. 58–64). Le relecteur a donc mal lu ce passage, et c'est en soi un signal : la phrase l. 60–61 peut être comprise de travers.

---

## Constats

### 🟡 CO-1. « Image récente » n'est jamais définie comme « battement récent » (l. 98–100, 205, 213, 252, 316–318)
G3 parle de 500 ms « sans image », alors que le contrat mesure `writerHeartbeatQpc`, et la boucle republie la dernière image même quand l'écran est immobile (l. 412). Recommandation : définir « récent » une seule fois, avec le champ exact.

### 🟡 CO-2. La règle « lecteurs 1 → 0 » n'est reliée à rien (l. 319–323, 382–384, 1272)
Le document ne dit pas ce qui se passe si l'utilisateur choisit l'écran alors qu'aucun lecteur n'est connecté (CUJ 1 et CUJ 4), ni si Teams met sa vidéo en pause. Le passage 0 → 1 n'est pas décrit non plus. Recommandation : écrire la règle pour « 0 lecteur dès le choix de la source » et justifier « 1 → 0 ».

### 🟡 CO-3. Le « nouveau Teams » et son processus hôte ne sont pas définis (l. 81, 138, 248, 292)
Le document ne dit pas quel processus charge réellement le filtre, ni sous quel compte et dans quelle session, alors que la sécurité de `Local\` en dépend (l. 286–293). Recommandation : nommer les processus et dire ce qui change si la vérification échoue.

### 🟡 CO-4. Windows 10 1903 promis, mais seulement 22H2 testé (l. 28, 82, 364, 462)
Le document ne dit pas si les builds 1903 à 21H2 sont pris en charge ou seulement tolérés. Recommandation : aligner la promesse et la matrice de test.

### 🟡 CO-5. Le budget G9 renvoie d'une section à l'autre (l. 124–127, 478–486, 718–720)
G9 renvoie au plan technique, qui renvoie au jalon 2, qui renvoie à la mesure. Le document n'a donc aucun critère d'acceptation chiffré. Recommandation : poser un seuil provisoire, ou dire explicitement que G9 n'est pas vérifiable avant le jalon 2.

### 🟡 CO-6. Installation : mécanisme et chemins incohérents (l. 459–476, 1252–1255, 1146)
`DllRegisterServer` est cité d'un côté et `regsvr32.exe /s` de l'autre. Le plan détaillé ajoute un sous-dossier `camera\` absent du plan technique. Recommandation : aligner les deux descriptions.

### 🟡 CO-7. Termes et documents cités sans définition ni lien
`concepts_brief.md` et « le brief » (l. 170, 490, 513, 731), `design_draft.md` (l. 800), « le plan de vérification » (l. 719), « Softcam » sans lien avant la l. 840. Recommandation : une phrase de définition et un lien à la première occurrence, ou une courte table des références.

### 🟡 CO-8. Les journaux du filtre sont décrits de deux façons (l. 349, 351, 913, 1141)
`camera-<processus>-<pid>.log` d'un côté, `camera-<exe>-<pid>.log` de l'autre. Le nombre de fichiers de rotation n'est pas donné dans le plan technique, et on ne sait pas quels journaux entrent dans l'export. Recommandation : unifier les noms et préciser la rotation et le contenu de l'export.

### 🟡 CO-9. `Unavailable` sert deux images, et la sortie de cet état n'est pas décrite (l. 101–104, 374–379, 998–999, 1085–1088)
Le même état sert l'image neutre ou l'image « source indisponible » selon la raison. La sortie de l'état après un moniteur perdu n'est pas décrite, et la table état × événement est annoncée sans être donnée. Recommandation : ajouter la table des transitions de sortie pour chaque raison.

### 🟡 CO-10. Les délais annoncés n'ont pas de méthode de mesure (l. 96, 196, 1317–1350)
Moins de 200 ms, moins d'1 s, 500 ms, lisibilité à 2 puis 4 flux : tout est vérifié « manuellement », sans méthode. Recommandation : décrire comment chaque délai est mesuré.

### 🟢 Nits
* **CO-11.** « Frame Server » (l. 516) n'est pas défini, mais n'apparaît que dans une alternative rejetée.
* **CO-12.** La convention « code en anglais, interface en français » (l. 705) arrive après les noms d'états anglais du plan technique (l. 368–369). La placer en tête.
* **CO-13.** Le renvoi « protocole décrit dans le plan de vérification » (l. 719) est trop vague.
* **CO-14.** L'alternative N est citée comme levier (l. 485) avant d'être définie (l. 618). Ajouter « voir Alternative N ».
* **CO-15.** La date de fin de support de Windows 10 (l. 531) n'a pas de source.
* **CO-16.** `docs/protocol.md` (l. 780–786) et le plan technique décrivent le même contrat. Dire lequel fait foi.
