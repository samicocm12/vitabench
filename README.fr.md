# Vitabench

*[English version](README.md)*

**Tester un homebrew ou un portage PS Vita sur un PC Windows, avec les limites de mémoire de la vraie console, avant de le copier sur la Vita.**

[Télécharger](../../releases) · [Tutoriel](#tutoriel) · [Ce qu'il ajoute à Vita3K](#ce-quil-ajoute-à-vita3k) · [Ce qu'il ne peut pas dire](#ce-quil-ne-peut-pas-dire)

![Vitabench pendant un essai : jauges de mémoire, événements et image du programme](docs/images/app-fr.png)

Vous déposez un `.vpk` terminé sur la fenêtre et vous appuyez sur Lancer. Pas besoin du code source. [Vita3K](https://vita3k.org) fait tourner le programme, et Vitabench se glisse entre le programme et le système. Il refuse ce que la console refuserait, puis écrit un rapport qui dit ce qui n'a pas marché et quoi essayer.

Il s'adresse à ceux qui écrivent des homebrews ou portent des jeux, et qui veulent moins d'allers-retours avec la console.

## Ce qu'il ajoute à Vita3K

Vita3K est un émulateur : son but est de faire marcher les programmes. Vitabench est un banc d'essai : son but est de trouver ce qui échouerait sur la console. **Il ne remplace pas Vita3K, il en a besoin**, et il ne le modifie pas.

| | Vita3K seul | Avec Vitabench |
|---|---|---|
| Plus de mémoire principale qu'il n'y en a | accepté : le compteur passe sous zéro et le programme continue | **refusé**, avec le nom du bloc, les quantités et l'adresse de l'appel |
| Mémoire vidéo ou contiguë pleine | refusé | refusé, **et expliqué dans le rapport** |
| Mauvaise taille de bloc, priorité ou cœur d'un fil, bloc libéré deux fois | pas de rapport | **signalé** |
| Mémoire libre pendant l'essai | pas de rapport | une courbe, seconde par seconde |
| Plantage | des lignes dans un journal | l'adresse dans votre programme, prête pour `addr2line` |
| Carte mémoire | vitesse du PC | ralentie, à peu près comme sur une console |
| Appels graphiques | pas de rapport | comptés par image |
| Deux versions de votre programme | à vous de voir | comparées côte à côte |
| Valeurs relevées sur une console | à vous de voir | comparées avec l'essai |
| Scripts | à vous de voir | ligne de commande, codes de sortie, `result.json` |
| Portages « so-loader » terminés | il manque une partie de `kubridge` et de `SceLibc` | la partie manquante est fournie |
| Vitesse du processeur et de la puce graphique | non imitée | **non imitée non plus** |

*Constaté avec Vita3K 0.2.1, build 4713. D'autres versions peuvent différer.*

Voici un rapport, ici pour l'exemple qui demande 400 Mo exprès :

![Rapport : mémoire principale refusée, explication, quoi essayer, courbe de mémoire et images](docs/images/report-fr.png)

## Ce qu'il ne peut pas dire

- **La vitesse sur la console.** Les images par seconde affichées sont celles du PC.
- Les caches, la chaleur, le comportement du firmware, les protections mémoire, le son, l'écran tactile et les boutons réels.
- Un tas C (`malloc`) plein, sauf en [compilant avec la couche](#compiler-avec-la-couche).
- La vitesse de la carte mémoire est approximative : elle a été mesurée sur une seule carte d'une seule console.

« Aucune limite atteinte » n'est pas une preuve. **Toujours finir par un essai sur une console.** Vita3K a aussi ses propres défauts d'image : vérifier une image douteuse sur une console avant de modifier le programme. Il lui arrive aussi de planter pendant qu'un programme se ferme normalement : le rapport le signale à part, sans l'imputer au programme.

## Tutoriel

### 1. Récupérer les deux programmes

Il faut Windows 10 ou 11, 64 bits.

- Télécharger [Vita3K](https://github.com/Vita3K/Vita3K) et le décompresser. Vitabench a été vérifié avec la **version 0.2.1, build 4713 (187b09ede)**.
- Télécharger `vitabench.zip` dans [Releases](../../releases) et le décompresser dans un dossier à lui.

Les programmes ne sont pas signés, donc Windows peut afficher un avertissement. On peut aussi [les construire soi-même](#construire-vitabench).

### 2. Premier lancement

Lancer `Vitabench.exe`. La fenêtre des réglages cherche Vita3K et contrôle ses réglages. Elle propose :

- **une copie pour les tests** (conseillé) : elle va dans le dossier `vita3k` de Vitabench, et la vôtre ne change pas ;
- ou de corriger le Vita3K que vous avez. Les anciens réglages restent à côté des nouveaux.

### 3. Essayer l'exemple

1. Choisir `hello-bench` dans la première liste, et `greedy` dans la deuxième.
2. Appuyer sur **Lancer**. Le programme demande 400 Mo, ce qu'aucune Vita ne peut donner.
3. Au bout d'une dizaine de secondes, appuyer sur **Arrêter**, puis sur **Rapport complet**.

Vous devez voir le rapport montré plus haut : mémoire refusée, avec la raison et quoi essayer.

### 4. Tester son propre programme

1. Déposer le `.vpk` sur la fenêtre.
2. S'il a besoin de fichiers, les mettre d'abord dans la carte mémoire émulée, comme sur la console : `ux0` est sous `portable\fs` dans le dossier `vita3k`.
3. Appuyer sur **Lancer**, utiliser le programme, puis appuyer sur **Arrêter**.

Vita3K ouvre sa propre fenêtre, qui peut rester noire : les images sont lues dans la mémoire vidéo du programme.

Aucun fichier de Sony n'est fourni, et la plupart des programmes n'en demandent pas. Ceux qui compilent des shaders en route, comme beaucoup de portages vitaGL, ont besoin de `libshacccg.suprx`, tiré de votre propre console, dans `ur0\data` des dossiers de Vita3K.

### 5. Lire le rapport, corriger, comparer

- **Ce qu'il faut regarder** donne chaque limite atteinte, avec une explication et une piste.
- Corriger le programme, relancer un essai, puis appuyer sur **Comparer...** pour voir ce qui a disparu et ce qui est nouveau.
- Quand il ne reste rien, copier le programme sur la console pour le vrai test.

Chaque essai laisse un dossier dans `reports` : `report.html`, `report.txt`, `result.json` pour les scripts, les images et les journaux. Pour montrer un résultat à quelqu'un, envoyer `report.txt` ou `result.json` : `vita3k.log` contient les noms de dossiers de votre PC, et `game.log` ce que votre programme écrit.

## Ligne de commande
```powershell
.\vitabench-cli.exe mon-portage.vpk --seconds 60
```

```powershell
.\vitabench-cli.exe hello-bench --run greedy --seconds 15
```

```powershell
.\vitabench-cli.exe --compare
```

La dernière met les deux derniers essais côte à côte : problèmes disparus, problèmes nouveaux, et tous les nombres. `--help` donne le reste.

### Codes de sortie

| Code | Sens |
|---|---|
| 0 | aucune limite atteinte |
| 1 | une limite a été dépassée |
| 2 | problème de réglage : fichier absent, option fausse |
| 3 | le programme a planté ou s'est arrêté de lui-même |
| 4 | Vitabench n'a pas pu entrer, ou l'étape attendue n'a pas été atteinte |
| 5 | différent des valeurs de la console données dans le profil |

## S'approcher de la console : un profil

**Créer un profil** écrit un petit fichier texte pour votre programme : où est son journal, quelles lignes prouvent qu'il est arrivé quelque part, quoi comparer. Voir [Les profils](docs/profiles.fr.md).

Un nombre compte plus que les autres : `main_kb`, la mémoire principale libre au départ du programme **sur une console**. Sans lui, la limite est le chiffre de Vita3K. Sur le seul portage où les deux ont été relevés, Vita3K donnait environ 8 Mo de trop.

## Compiler avec la couche

Inutile, sauf pour voir un tas C plein. L'éditeur de liens met les mêmes contrôles dans le programme. Aucun fichier source ne change (CMake 3.19 ou plus) :

```sh
cmake -S mon-portage -B build-bench -DCMAKE_PROJECT_INCLUDE=/chemin/vers/vitabench/layer/vitabench.cmake -DVITABENCH_TARGET=mon_programme
cmake --build build-bench
```

`mon_programme` est le nom donné à `add_executable`. Le début de [vitabench.cmake](layer/vitabench.cmake) montre comment faire la même chose depuis un `CMakeLists.txt`. **Ne jamais copier une telle version sur une console.** Vitabench la reconnaît, et ne la contrôle pas deux fois.

## Construire Vitabench

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

Les deux programmes ne demandent rien : le compilateur est livré avec Windows. Le greffon et l'exemple demandent [VitaSDK](https://vitasdk.org) et CMake. `-Release` fabrique aussi `vitabench.zip`.

## Comment ça marche

Vita3K 0.2.1 charge les greffons listés dans `tai/config.txt`, comme une console modifiée. Le temps d'un essai, Vitabench écrit une liste qui ne contient que le sien ; la vôtre, s'il y en a une, est mise de côté et revient ensuite. Le greffon détourne les appels système du programme, et eux seuls, vers ses contrôles. Pour les portages « so-loader », il fournit aussi ce qui manque à Vita3K de `kubridge` et des fonctions de fichiers de `SceLibc`.

## Ce qui a été vérifié

Sur un seul PC (Windows 10, NVIDIA GTX 1070), avec une seule console pour la comparaison :

- l'exemple, avec ses 400 Mo refusés, son plantage retrouvé, et l'auto-test ;
- 12 exemples de VitaSDK, dont un en C++, en `.vpk` terminés. 11 tournent. `json` plante : Vita3K ne fournit pas la bibliothèque qu'il utilise, et le rapport le dit ;
- l'exemple `rotating_cube` de vitaGL ;
- un portage de jeu Android (so-loader, vitaGL), en `.vpk` terminé : même nombre d'appels graphiques par image que la console dans les 8 familles comptées, et mémoire principale libre à 2 Mo près à 4 moments, une fois le chiffre de départ ajusté à l'intérieur de son arrondi.

Non vérifié : programmes faits avec SDL ou vita2d, programmes en plusieurs modules, autres cartes graphiques, autres versions de Vita3K, Windows 11.

## Pour aller plus loin

- [Les profils](docs/profiles.fr.md), et [un exemple avec toutes les lignes](docs/example-profile.ini) (en anglais).
- [Estimer la vitesse](docs/calibration.fr.md) : possible, avec vos propres mesures sur console.

## Licence

MIT, voir [LICENSE](LICENSE). Vita3K (GPL v2) est lancé comme un programme séparé ; rien de son code n'est ici. Pas de code non plus de vitaGL, de kubridge, de taiHEN, des projets so-loader ni de Sony. Vitabench n'est affilié ni à Sony, ni à Vita3K, ni à un éditeur de jeux. À utiliser avec des programmes et des fichiers de jeu qui vous appartiennent.
