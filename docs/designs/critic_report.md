# Goldfish Review Report — Étape 7 : revue critique (Critic Review)

**Target:** `docs/designs/sharemydesktop.md` (`1-702`, FeatureRange)
**Mode :** consolidé (une seule passe, sans boucle de revue). **Standard :** `feature-spec-standard` (design_critic, structural) ; aucun (style). **Contexte :** aucun fichier supplémentaire.

## Reviewer Status

| Reviewer | Status |
| --- | --- |
| `design_critic` | completed |
| `structural` | completed |
| `style` | completed |

Bilan après dédoublonnage : 2 🔴 Blocker, 14 🟡 Major, 14 🟢 Nit.

## Prioritized Findings (Blockers -> Major -> Nits)

### CR-B1. Alternatives A (OBS) et B (ManyCam, XSplit) rejetées sans preuve - Severity: Blocker
* **Reviewer Lens:** `design_critic` (Blocker), `structural` (Major), `style` (Nit)
* **Affected Scope:** `Lines 49-56, 493-511`
* **Discrepancy Description**: L'alternative A justifie à elle seule l'existence du projet. Son rejet repose sur « trop compliqué » sans critère vérifiable. Les fonctions d'OBS qui pourraient combler l'écart (raccourcis, scène de repli, `--startvirtualcam`, `--scene`, profils) ne sont pas discutées. B est « non évalué », mais un défaut lui est attribué (« pas de maîtrise des règles de confidentialité »). Le coût de développement et de support d'un composant natif, signé et maintenu par une seule personne n'est comparé à rien.
* **Rationale & Recommendation**: Le standard demande des raisons concrètes de rejet. Dire ce qu'un OBS portable préconfiguré ne sait pas faire, ou ce qui a été essayé. Chiffrer les licences face au coût de maintenance. Retirer le défaut non évalué de B. Remplacer le préfixe « Rejected by author » (18 occurrences) par un critère technique ou de périmètre.

### CR-B2. La garantie « jamais d'image figée de l'écran » n'est pas tenue si la capture se bloque - Severity: Blocker
* **Reviewer Lens:** `design_critic` (B2 et M4) ; recoupe ZO-N7, IC-1 (étape 5) et CO-1 (étape 6)
* **Affected Scope:** `Lines 91-104, 208-215, 266-270, 302-303, 316-318, 373-377, 390-392, 401-418`
* **Discrepancy Description**: WGC ne livre rien si l'écran ne change pas, et la boucle republie la dernière image. Une capture bloquée (bureau sécurisé UAC, DWM, GPU) ressemble donc à un écran immobile. Le battement de boucle reste frais, et le filtre ne bascule jamais à l'image neutre. Le diagramme cite « événements système (verrou, UAC, moniteur) » sans nommer le mécanisme qui détecte l'UAC. Les champs `contentKind` et `timestampQpc` existent mais ne servent pas à cette décision.
* **Rationale & Recommendation**: Pour chaque cas (UAC, verrouillage, moniteur perdu, changement de résolution, veille), donner le signal exact et son test. Ajouter un chien de garde de vivacité de la source, indépendant de la boucle. Prévoir un test d'acceptation de l'UAC.

### CR-M1. Aucune section « Risks & Mitigations » - Severity: Major
* **Reviewer Lens:** `structural`, `design_critic`
* **Affected Scope:** document entier (risques dispersés l. 66-76, 155-185, 673-689)
* **Discrepancy Description**: Le standard exige cette section. Plusieurs risques ne sont traités nulle part : dérive de plateforme (DirectShow face à Media Foundation), hôtes durcis (sandbox, intégrité du code), EDR ou antivirus, fuites par notifications toast, contenus HDR ou DRM, dépendance à un seul mainteneur, limites (2 à 4 flux, 16 lecteurs, 4K).
* **Rationale & Recommendation**: Ajouter une section H2 en tableau (risque, probabilité, impact, mitigation, critère d'arrêt), avec un re-test de la matrice à chaque version majeure de Teams, Edge et Chrome.

### CR-M2. Accès à `Local\` depuis Chrome, Edge et WebView2 supposé par analogie - Severity: Major
* **Reviewer Lens:** `design_critic` ; recoupe CO-3 (étape 6), IC-6 (étape 5)
* **Affected Scope:** `Lines 163-166, 286-293, 319-323`
* **Discrepancy Description**: Les processus de capture des navigateurs peuvent tourner à intégrité faible ou en AppContainer. Or le filtre doit **écrire** la table des lecteurs. « La caméra d'OBS le laisse penser » est une analogie, pas une preuve. Seul le risque « autre utilisateur » est traité, pas celui d'un autre processus du même utilisateur.
* **Rationale & Recommendation**: En faire un critère go/no-go du jalon 1 pour les trois hôtes. Définir explicitement la DACL et le niveau d'intégrité. Faire en sorte que la lecture de l'image marche même si l'écriture de la table échoue.

### CR-M3. Le contenu de la mémoire partagée n'est pas validé alors que le filtre tourne dans Teams - Severity: Major
* **Reviewer Lens:** `design_critic`
* **Affected Scope:** `Lines 294-329, 681-683`
* **Discrepancy Description**: N'importe quel processus de l'utilisateur peut créer l'objet avant l'application ou le modifier. Aucune vérification n'est décrite : taille réelle du mapping, bornes, dimensions, nombre de tentatives du seqlock. Une lecture hors bornes fait planter Teams, et la règle « aucune exception » ne couvre pas ce cas.
* **Rationale & Recommendation**: Vérifier dans le filtre que la taille du mapping vaut au moins `headerSize + 3 × taille NV12`, et contrôler `width`, `height` et `pixelFormat`. Borner les tentatives sans attente active. Côté application, vérifier qu'elle est bien le créateur de l'objet.

### CR-M4. L'arrêt d'urgence dépend du fil UI - Severity: Major
* **Reviewer Lens:** `design_critic` ; recoupe IC-2 (étape 5)
* **Affected Scope:** `Lines 95-97, 109-110, 371-372, 436-438`
* **Discrepancy Description**: `RegisterHotKey` livre ses messages au fil WPF. Un fil occupé retarde l'arrêt, et la cible de 200 ms n'est pas défendue dans ce cas. Le document ne dit pas que l'arrêt écrit l'image neutre directement, sans attendre la boucle.
* **Rationale & Recommendation**: Enregistrer le raccourci sur un fil dédié, publier l'image neutre avant de notifier l'interface, et mesurer le pire cas.

### CR-M5. La latence d'arrêt est promise côté émetteur, pas côté destinataires - Severity: Major
* **Reviewer Lens:** `design_critic`
* **Affected Scope:** `Lines 95-97, 202-206`
* **Discrepancy Description**: « L'image suivante envoyée à Teams » ignore les images déjà encodées ou en transit, qui restent visibles chez les destinataires.
* **Rationale & Recommendation**: Reformuler la garantie, mesurer le délai de bout en bout et l'indiquer aux utilisateurs.

### CR-M6. Les lecteurs ont une sémantique floue et pas de cas limites - Severity: Major
* **Reviewer Lens:** `design_critic` ; recoupe ZO-N6, IC-7 (étape 5) et CO-2 (étape 6)
* **Affected Scope:** `Lines 189-198, 319-323, 382-384`
* **Discrepancy Description**: Le cas « 0 lecteur au moment du choix de l'écran » n'est pas défini, alors que le CUJ 1 le suppose implicitement. Un onglet suspendu ou une vidéo coupée renvoie l'utilisateur en `Neutral` sans qu'il le sache. Rien n'est dit si plus de 16 lecteurs se présentent.
* **Rationale & Recommendation**: Documenter le comportement avec 0 lecteur, notifier l'utilisateur de la transition automatique et définir le cas des 16 cases pleines.

### CR-M7. L'affirmation « Softcam éprouvé avec Teams » et les autres résultats de test ne sont pas étayés - Severity: Major
* **Reviewer Lens:** `design_critic` (M8), `style` (M4, N1)
* **Affected Scope:** `Lines 51-52, 58-64, 522-525, 598-616`
* **Discrepancy Description**: Aucune source n'est citée pour Softcam avec Teams. « DirectShow est prouvé et couvre aussi Windows 10 » dépasse le test OBS décrit, et l'Open Question l. 163-166 admet elle-même que l'alimentation depuis C# n'est pas prouvée. Le test à 2 puis 4 flux n'est pas décrit (OS, version de Teams, machines, méthode). Le motif de rejet de L s'applique aussi au fork.
* **Rationale & Recommendation**: Décrire le test en une phrase. Remplacer « prouvé » par « observé avec OBS sur ... ». Ajouter l'hypothèse Softcam aux Open Questions, avec la preuve attendue.

### CR-M8. Format NV12 unique, sans repli - Severity: Major
* **Reviewer Lens:** `design_critic` ; recoupe ZO-N8 (étape 5)
* **Affected Scope:** `Lines 181-183, 339-341, 408`
* **Discrepancy Description**: Si un hôte refuse le NV12, G1 échoue sans plan B. L'espace colorimétrique (BT.709, plage limitée) n'est pas annoncé dans le type de média, alors que beaucoup de clients supposent BT.601.
* **Rationale & Recommendation**: Prévoir un second type (YUY2 ou RGB32) ou un plan B explicite au jalon 1, et annoncer l'espace colorimétrique.

### CR-M9. Les journaux du filtre peuvent manquer dans les hôtes sandboxés - Severity: Major
* **Reviewer Lens:** `design_critic`
* **Affected Scope:** `Lines 116-117, 348-352, 451-455`
* **Discrepancy Description**: L'écriture dans `%LOCALAPPDATA%` peut être redirigée (nouveau Teams packagé en MSIX) ou refusée (sandbox du navigateur), alors que ce journal est central pour G7.
* **Rationale & Recommendation**: Vérifier l'écriture depuis chaque hôte au jalon 1. Prévoir un repli, et faire signaler par l'export « aucun journal du filtre trouvé ».

### CR-M10. G4 repose sur la bordure native, non vérifiée sous Windows 10, et la matrice ne couvre pas 1903 à 21H2 - Severity: Major
* **Reviewer Lens:** `design_critic` (M11), `style` (M6) ; recoupe CO-4 (étape 6)
* **Affected Scope:** `Lines 24-28, 82, 105-108, 173-176, 364-367, 528-535`
* **Discrepancy Description**: La bordure est présentée comme acquise, alors que les Open Questions admettent un doute. « Certains builds » (l. 176) et « ajouté en 2004 » (l. 366) divergent. Le plancher 1903 n'est pas testé, et le maintien de Windows 10 n'est pas justifié par des données.
* **Rationale & Recommendation**: Faire de l'icône de notification le garde-fou garanti et de la bordure un complément. Citer les builds exacts. Aligner le plancher sur la matrice testée.

### CR-M11. G9 n'a aucune cible vérifiable - Severity: Major
* **Reviewer Lens:** `design_critic` (M12), `style` (M5) ; recoupe CO-5 (étape 6)
* **Affected Scope:** `Lines 124-127, 478-486, 684-685`
* **Discrepancy Description**: Les renvois tournent en rond, sans aucun seuil (% de CPU, % de GPU, mémoire). « Presque rien » et « coût acceptable » ne sont pas mesurables.
* **Rationale & Recommendation**: Fixer un budget provisoire chiffré sur une configuration de référence, marqué « à confirmer », comme G3 le fait pour ses délais.

### CR-M12. La compatibilité des hôtes et le risque de plateforme ne sont pas évalués - Severity: Major
* **Reviewer Lens:** `design_critic`
* **Affected Scope:** `Lines 157-162, 513-526, 693-695`
* **Discrepancy Description**: Les politiques d'intégrité du code des hôtes et l'abandon progressif de DirectShow pour les caméras virtuelles ne sont pas traités. Le document ne dit pas qui détecte une casse après une mise à jour de Teams.
* **Rationale & Recommendation**: Ajouter une revue de compatibilité à chaque version, avec un critère d'arrêt chiffré (l. 184-185).

### CR-M13. L'image servie en cas de problème est contradictoire, et `Unavailable` sert deux images - Severity: Major
* **Reviewer Lens:** `style` (M1, M2), `design_critic` (N4) ; recoupe CO-9 (étape 6)
* **Affected Scope:** `Lines 23-25, 91-104, 267, 373-379`
* **Discrepancy Description**: L'Overview promet l'image neutre « dès qu'un problème survient », alors que G3 prévoit aussi l'image « source indisponible ». Le même état `Unavailable` sert l'une ou l'autre selon la raison.
* **Rationale & Recommendation**: Corriger l'Overview et ajouter une table état → image servie → raison affichée.

### CR-M14. CUJ 3 affiche une raison impossible - Severity: Major
* **Reviewer Lens:** `style`
* **Affected Scope:** `Lines 208-216, 380-381`
* **Discrepancy Description**: « Application arrêtée » ne peut pas apparaître dans une application qui a planté.
* **Rationale & Recommendation**: Retirer cette raison, ou dire où elle apparaît (journal du filtre, prochain lancement).

### Nits
* **CR-N1 (`design_critic`) :** DXGI Desktop Duplication, l'alternative évidente à WGC, n'est pas comparée (l. 580-587).
* **CR-N2 (`design_critic`, `structural`, `style`) :** `concepts_brief.md`, « le brief » et le plan d'implémentation sont cités sans lien (l. 170-172, 490, 513, 658, 685). La phrase l. 170-172 ne se comprend pas seule.
* **CR-N3 (`design_critic`) :** incohérences internes. CUJ 3 dit « jamais figée » alors que le filtre peut rejouer jusqu'à 500 ms (l. 213). G6 dit « jamais sans raison » alors que la webcam reste ouverte sans lecteur (l. 112-114).
* **CR-N4 (`design_critic`) :** l'image « source indisponible » n'a pas de contenu défini dans cette partie. L'image neutre existe en deux exemplaires (C++ et C#), et leur synchronisation n'est pas décrite dans cette partie.
* **CR-N5 (`design_critic`) :** le modèle mémoire entre les deux langages (`Volatile`/`Interlocked` côté C#, `std::atomic` côté C++) et l'ordre des écritures du seqlock ne sont pas précisés (l. 309-314).
* **CR-N6 (`design_critic`) :** le retour arrière par réinstallation du MSI précédent est bloqué par défaut par WiX (rétrogradation interdite) (l. 686-687).
* **CR-N7 (`design_critic`) :** fuites hors flux non traitées : notifications toast, fenêtres de l'application capturées, HDR, contenus protégés (l. 66-70).
* **CR-N8 (`design_critic`) :** le ZIP de diagnostic peut contenir des noms de machine, d'utilisateur ou de fichiers. Dire ce qui est caviardé (l. 451-455).
* **CR-N9 (`design_critic`, `style`) :** valeurs non précisées. La taille limite de l'image importée n'est pas chiffrée (l. 399). « Bureau à distance (à vérifier) » mélange non-objectif et inconnue ; le déplacer dans les Open Questions (l. 150). Les environnements VDI ne sont pas cités.
* **CR-N10 (`structural`) :** les alternatives G et K doublonnent des Non-Goals (l. 145-146, 142-143, 557-558).
* **CR-N11 (`structural`) :** ordre des sections. Open Questions et NFR seraient mieux près de l'architecture et vers la fin. Les séparateurs `---` sont incohérents (l. 7, 671, 701).
* **CR-N12 (`structural`) :** CUJ 3 regroupe trois déclencheurs ; le scinder. Coupures de ligne irrégulières (l. 170-172, 414-416). Les métadonnées sont en anglais.
* **CR-N13 (`style`) :** qualificatifs non mesurés : « trop compliquée », « meilleure qualité », « coûteux », « fragile », « petite », « gère mieux les DPI ». Chiffrer ou retirer.
* **CR-N14 (`style`) :** redondances (« suivre, pas lire » ×3 ; « aucune exception, aucune allocation, aucun verrou » ×3). Terminologie flottante (anneau, mémoire partagée, tampons ; « battement » ; « i/s »). « En moins d'une seconde » (CUJ 1, l. 196) n'a pas de cible dans les Goals.
