# Étape 8 : revue intermédiaire en vue d'ensemble (Intermediate Zoom Out)

**Cible :** `docs/designs/sharemydesktop.md` (lignes 1–1357)
**Standard :** `zoom-out-standard`. **Contexte :** `docs/designs/zoom_out_report.md`.

| Relecteur | Statut |
| --- | --- |
| `zoom_out` | completed |

Bilan : 0 🔴 Blocker ; 6 🟡 Major (5 repris de l'étape 5, 1 nouveau) ; 11 🟢 Nit (8 repris, 3 nouveaux).

> Contexte d'exécution : la revue a été lancée en mode consolidé, donc le document n'a pas été modifié entre l'étape 5 et cette étape. L'audit des « ajouts dus aux revues de compréhension et de critique » est donc sans objet. Le relecteur le confirme : il n'a trouvé aucun ajout qui fasse dériver la conception, et les numéros de ligne du rapport initial correspondent toujours au document.

## Statut des constats de l'étape 5

| Constat | Statut | Remarque |
| --- | --- | --- |
| ZO-M1 Plan détaillé au niveau du code | toujours valide | Les doublons divergent déjà : « 0 lecteur → Neutral » est testé (l. 1272) mais absent de la liste des événements (l. 998). |
| ZO-M2 GPU puis SIMD figé avant mesure | toujours valide | L'item 39 prévoit deux implémentations (vectorisée et scalaire) d'un code non mesuré. |
| ZO-M3 Build du filtre dépendant de .NET | toujours valide | `neutral_nv12.bin` est « généré au build et non versionné » (l. 907). |
| ZO-M4 Faire ou acheter non évalué | toujours valide | Le responsable de maintenance n'est toujours pas nommé (l. 184). |
| ZO-M5 Journal maison | toujours valide | — |
| ZO-N1 à ZO-N8 | toujours valides | ZO-N8 : le critère du jalon 1 (l. 711–716) ne fait pas du NV12 un critère d'arrêt. |
| IC-1, IC-2, IC-4 | toujours présents | Ils touchent la sûreté, objectif central du document. |
| IC-3 | inchangé | La capture d'une fenêtre reste un Non-Goal et figure dans Future Improvements (l. 697). |

## Nouveaux constats

### 🟡 ZO-M6. La règle « 0 lecteur → Neutral » contredit l'usage normal et n'apporte qu'un gain de sûreté faible (l. 112–115, 382–384, 1272)
* **Écart :** chaque coupure de caméra dans Teams fait perdre la source choisie. Le gain de sûreté est faible, car le flux ne sort de toute façon que vers un lecteur. La table de 16 cases, `CountActiveReaders` et `ReadersChanged` n'existent que pour cette règle et pour l'écran « État ».
* **Recommandation :** soit en faire un but explicite justifié dans G3 (avec un CUJ), soit retirer la règle de la v1 et garder le compteur pour le diagnostic seulement.
* **Recoupements :** ZO-N6 et IC-7 (étape 5), CO-2 (étape 6), CR-M6 (étape 7), IR-B3 et IR-M8 (étape 9). Ce point a été relevé dans les cinq étapes.

### 🟢 Nits
* **ZO-N9. Alternatives triviales ou hors sujet (l. 546–596) :** F, G, H, I et J occupent plus de 50 lignes. Les regrouper dans une liste « Écartées d'emblée », une ligne chacune.
* **ZO-N10. Contradiction sur la conversion NV12 (l. 623–626 contre l. 1072–1078 et 1228–1234) :** voir ZO-M2. Le banc de mesure du jalon 2 (`TestPatternWriter --screen`) doit rester minimal.
* **ZO-N11. Le critère du jalon 1 est écrit deux fois (l. 711–716 et l. 1332–1336) :** les seuils de couverture (90 % et 85 %) sont figés avant le moindre code.
