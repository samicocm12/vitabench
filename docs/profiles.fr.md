# Les profils

*[English version](profiles.md)*

Un profil est un fichier texte du dossier `profiles`. Un programme se teste aussi sans profil : celui-ci ajoute ce que vous seul savez. **Créer un profil** dans la fenêtre, ou `--new-profile NOM PROGRAMME`, en écrit un premier. [hello-bench.ini](../profiles/hello-bench.ini) est un court exemple qui marche ; [example-profile.ini](example-profile.ini) montre toutes les lignes, avec des nombres inventés. Les lignes qui commencent par `#` sont des commentaires. Les motifs sont des expressions régulières .NET, appliquées à chaque ligne du journal du programme.

`${nom}` est remplacé par la valeur donnée sous `[variables]` dans votre `settings.ini` : un profil se partage donc sans montrer vos dossiers. Les fichiers du PC peuvent aussi être relatifs au profil. Ceux de la carte émulée doivent être sous `ux0:data/` ; tout le reste est refusé.

| Section | Contenu |
|---|---|
| `[game]` | `name` ; `vpk` : le programme, ou un dossier de compilation, dont le `.vpk` le plus récent est pris ; `log` : le journal du programme sur la carte (sans lui, la sortie de Vita3K est lue) ; `must_reach` : une étape, sinon code 4 ; `pictures` : secondes entre deux images, 0 pour aucune |
| `[need]` | fichiers qui doivent déjà être sur la carte, un par ligne |
| `[clean]` | fichiers effacés avant chaque essai |
| `[copy]` | `ux0:data/... = fichier du PC` |
| `[write]` | `ux0:data/... = texte`, pour les réglages du programme |
| `[limits]` | `main_kb` : mémoire principale libre au début de `main()`, relevée sur une console |
| `[card]` | `open_us`, `read_kbs`, `write_us` : coût d'ouverture d'un fichier, vitesse de lecture, coût d'une écriture. Par défaut : 1500, 13800, 8000 |
| `[steps]` | `nom = motif` : heure de la première ligne qui correspond |
| `[stops]` | `nom = motif` : le programme abandonne, code 3 |
| `[measures]` | `nom = motif` avec un nombre entre parenthèses. Le dernier est gardé, ou le premier avec `first ` devant le motif |
| `[reference]` | `nom = valeur` ou `nom = valeur +-marge` : valeur relevée **sur une console** |
| `[journal]` | `nom = motif` : lignes à garder dans le rapport |
| `[crash]` | pour les portages so-loader : `module_base` (adresse de chargement) et `symbols` (sortie de `arm-vita-eabi-nm -C`), pour nommer la fonction |
| `[time]` | voir [Estimer la vitesse](calibration.fr.md) |

`[section@nom]` complète ou remplace `[section]` quand l'essai `nom` est choisi.

## Relever `main_kb` sur une console

Écrire ceci dans le journal du programme, tout au début de `main`, et lancer une fois la version normale sur la Vita :

```c
SceKernelFreeMemorySizeInfo m = { .size = sizeof(m) };
sceKernelGetFreeMemorySize(&m);
/* m.size_user / 1024 est main_kb */
```

## Valeurs de référence

Elles nomment une mesure du profil, ou une valeur de la couche : `start.main_kb`, `main_kb`, `cdram_kb`, `phycont_kb` (mémoire libre), `heap_kb` (utilisé, seulement en compilant avec la couche), `threads`, `gpu_main_kb`, `gpu_cdram_kb` (libre dans les réserves de vitaGL), et par image `scenes`, `draws`, `programs`, `textures`, `streams`, `uniforms`.

- Sans `[reference]`, le rapport écrit « pas de comparaison ». Ne pas y mettre un nombre venu du banc lui-même : il ne prouverait rien.
- La mémoire principale libre s'affiche par pas de 1024 Ko, arrondie vers le bas, sur la console comme ici : donner une marge d'au moins 1024. C'est vrai aussi pour `main_kb` : le vrai chiffre dépasse celui que l'on lit de 1023 Ko au plus, et cela suffit à déplacer d'un pas les relevés suivants. Un multiple de 1024 est pris pour une telle lecture, et le banc vise le milieu du palier ; tout autre nombre est pris tel quel.
- Comparer les appels dans une scène immobile, à partir de la même sauvegarde.
