# Estimer la vitesse

*[English version](calibration.md)*

Vitabench n'imite pas la vitesse de la console. Sans section `[time]`, le rapport écrit « pas d'estimation », et c'est la bonne réponse pour un nouveau portage.

Une estimation est possible avec vos propres mesures sur console. Si le banc fait les mêmes appels que la console, ce qu'il faut d'abord vérifier, une formule réglée sur la console peut s'appliquer aux nombres du banc.

1. Faire écrire au portage, toutes les 5 secondes environ, un nombre (de dessins par image, par exemple) et le temps de son fil de rendu, en millisecondes.
2. Jouer sur la console dans **beaucoup de lieux différents**, légers et chargés. Écarter les chargements, et les moments au plafond de 60 images/s : le fil attend l'écran, son temps ne dit rien.
3. Écrire une ligne par mesure dans un fichier, `nombre,millisecondes,lieu`. Les mesures d'un même lieu, ou de la même minute, doivent porter le même nom de lieu.
4. Lancer `python tools/fit_time.py mesures.csv`. L'outil règle `temps = fixe + par_unité x nombre`, le vérifie sur des lieux laissés de côté, et affiche la section `[time]`.
5. La coller dans le profil, et donner à `count` le nom de la mesure, ou `state.draws` pour le compte de la couche.

Si l'erreur est grande, ne pas utiliser la formule.

## Ce qu'elle vaut

Elle n'a été essayée que sur un seul portage. Sur des lieux laissés de côté, l'erreur était de 7 % neuf fois sur dix, et de 18,5 % au pire.

- **Elle vaut pour un programme, une version et une fréquence.** Celle d'un autre programme ne vaut rien.
- **Elle ne voit pas une optimisation du code** : même nombre, même estimation. Compter les instructions du processeur a aussi été essayé, et a échoué : des gains égaux sur la console étaient prévus vingt fois différents.
- Hors du domaine mesuré, le rapport le dit et ne donne pas de chiffre.
