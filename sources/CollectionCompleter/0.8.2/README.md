# Collection Completer — 0.8.2 TEST

Plugin administrateur, Jellyfin Server 12.4.0, .NET 10, Windows natif. Aucun fichier média ni métadonnée de média n’est modifié. Les collections sont modifiées uniquement après simulation et confirmation manuelle.

## Version 0.8.2 DEV
- À venir : regroupement des épisodes par identifiant de série puis par saison ; films conservés individuellement. Tri des groupes par prochaine date, dernière date, nom A–Z / Z–A ou type. Les dates inconnues restent en fin de liste pour les tris chronologiques.
- Fiches de séries : sections Saison X, épisodes spéciaux, tri par numéro d’épisode, date ou titre. Fiches de sagas : tri par date et titre. Pagination du détail par saison, chargement des lignes à l'ouverture du groupe.
- Aucun changement des données Jellyfin ni du contrat Media Support.
 
## Version 0.8.1 DEV
- Bouton « Ajouter aux demandes » pour les films et séries à venir ou annoncés, directement dans la liste À venir, les fiches et les résultats thématiques ; un clic, sans confirmation supplémentaire. Les demandes de contenus déjà sortis conservent leur confirmation.
- API Media Support v1 authentifiée par la session Jellyfin : état envoyé, déjà demandé ou déjà disponible, protection contre les clics répétés. Erreur explicite et possibilité de réessayer. Pas de vote ou d'approbation automatique ; les épisodes individuels, contenus possédés ou annulés ne sont pas éligibles.
 
## Version 0.8.0 DEV
- Refonte des espacements, menus natifs contrastés, affiches, origine et motif des propositions ; distinction entre médias possédés et membres de la collection Jellyfin.
- Détection locale des sagas via TmdbCollection et TmdbCollectionName, relecture périodique déclenchée par événements groupés (30 s, rattrapage toutes les 10 minutes). Une seule passe locale par lot, sans appel externe ; comparaison de l'inventaire pour invalider les résumés modifiés. Les options permettent de désactiver la détection en arrière-plan, régler le seuil de films distincts (2–20) et retirer les suffixes des nouveaux noms. Les versions d'un même film TMDb sont dédupliquées, une version déjà associée reste préférée.
- Références TMDb complètes et dates de sortie : analyse distante manuelle ; les propositions locales sans catalogue distant sont explicitement partielles et ne servent pas à déclarer une saga complète.
- Réutilisation des collections officielles existantes par identifiant TMDb, sans dépendance à TMDb Box Sets ni The Dwarf's Hammer. Aucune suppression, création ou modification native pendant la détection.
- Mes collections : filtre Films / Séries / Mixtes / Autres. Fiches Jellyfin Web administrateur via Injector : saisons manquantes sur les séries, épisodes manquants de la saison affichée et liens de collection. Vérification des épisodes présents par numérotation standard ; les ordres alternatifs gardent le rapprochement prudent du dernier résultat.
- Conception inspirée des dépôts publics MIT [TMDb Box Sets](https://github.com/jellyfin/jellyfin-plugin-tmdbboxsets) et [The Dwarf's Hammer](https://github.com/Kamoba/jellyfin-plugin-thedwarfshammer), réimplémentation autonome. Aucune bibliothèque ou DLL de ces plugins. Les tags d'un ancien plugin ne sont pas modifiés ; désactiver son script Injector et désinstaller les anciens plugins uniquement après test.
 
## Version 0.7.0 DEV
- Suppression de Sans collection, y compris via Injector. Aucun classement forcé des films indépendants.
- Accueil Gestion en quatre actions : Suggestions, Mes collections, Thèmes, Historique. Suggestions par catégorie, sélection groupée facultative, détails et simulation à la demande ; formulaire thématique masqué jusqu'à son utilisation.
- Résumés paginés (30 par page), index de correspondance par identifiant, nom et membre ; cache de 45 secondes des résumés, actualisation manuelle possible. Les détails et confirmations restent vérifiés à partir de la bibliothèque.
- Tableaux de bord regroupés, lecture des modifications simplifiée. Aucune modification native automatique.

## Version 0.6.0 DEV
- Suppression du mécanisme de protection spécifique au plugin. Les anciens marquages sont ignorés. Les collections personnalisées et les collections dont les métadonnées sont verrouillées peuvent être modifiées en composition après relecture, simulation et confirmation. Pas de modification des métadonnées, pas de déverrouillage.
- Choix explicite d'une collection cible en cas de correspondance incertaine ; édition manuelle de toute collection existante ; association mémorisée après validation. Retraits explicites même si la référence est partielle. Historique et vérification de l'état courant conservés.
- Vue Sans collection (films/séries, inventaire réel) ; signalement des nouveaux médias non identifiés dans le dernier catalogue.
- Intégration Jellyfin Web optionnelle par Injector : script disponible dans Configuration, liens vers les collections et références manquantes/à venir sur fiches, vue Sans collection dans les pages films/séries. Les données restent réservées aux administrateurs. Aucune injection automatique, aucun tag technique, aucune modification du client natif Android/TV.
- L'analyse complète reste déclenchée manuellement. Les nouvelles correspondances thématiques se rafraîchissent après analyse ou à la demande comme en 0.5.
 
## Version 0.5.0 DEV
- Suppression de l'onglet Manquants redondant ; filtre ciblé dans les fiches Collections et Séries. Compteurs et export CSV conservés.
- Bouton Générer la collection sur les cartes et fiches des univers validés. Sélection, simulation et confirmation obligatoires.
- Thèmes enregistrés avec résultats persistants ; actualisation locale après une nouvelle analyse lors de l'ouverture de la gestion thématique, ou à la demande. Nouveaux médias signalés jusqu'à leur ajout validé ; aucune modification automatique des collections.
- Suggestions issues des genres, réalisateurs et studios de la médiathèque ; modèles de thèmes modifiables, filtre par type de média, distinction réalisation/distribution, score indicatif et raisons de correspondance.
- Recherche TMDb optionnelle (films/séries et crédits par personne, limitée, non exhaustive ; genre/studio/livre uniquement local). Résultats distants conservés jusqu'à une nouvelle recherche.
 
## Version 0.4.0 DEV
- Univers : catalogue local par œuvre, distinct des statistiques par épisode. Propositions issues de collections mixtes, mots-clés explicites de franchise TMDb, titres apparentés entre types de médias et relations AniList. Indices à valider, aucun catalogue exhaustif.
- Fiches par catégorie (films, séries, livres, animés, autres), possédés/manquants/à venir, recherche locale et TMDb (films/séries), ajout manuel des références absentes, édition et exclusion des propositions.
- Les anciens préréglages sont retirés de la configuration active et sauvegardés dans `universes-legacy-0.3.json` ; les univers personnalisés sont conservés. Une nouvelle analyse est nécessaire après mise à jour. Les références manuelles sans identifiant sont rapprochées uniquement sur un titre et un type exacts et uniques.
- Validation d'une fiche indépendante de la simulation Jellyfin ; les collections existantes personnalisées restent protégées. Les regroupements transversaux peuvent chevaucher les sagas. Toute simulation devient invalide si sa fiche est modifiée.
- Catalogue livré par une route dédiée pour éviter d'alourdir le tableau de bord. Pas de source externe pour les livres ; ajout manuel.
 
## Version 0.3.0 DEV
- Onglets Collections (sagas), Séries et Univers distincts ; filtres conditionnels et dates JJ/MM/AAAA.
- Chargement ciblé de chaque vue de gestion, index des membres, regroupement des épisodes et affichage par lots de 40.
- Collections vides, isolées ou potentiellement dupliquées signalées ; médias hors référence signalés uniquement lorsque la référence est complète.
- Protection individuelle supplémentaire, contrôlée avant simulation, application et annulation.
- Validation groupée de 20 propositions d'ajout maximum avec simulation explicite, résultats individuels et historique ; pas de transaction globale.
- Regroupement non destructif des doublons TMDb certains : ajout des membres à la cible, conservation de la source. Aucune suppression de collection source.
- Refonte des univers et de l'interface complète différée.

## Correctif 0.1.1
- Utilisation de ApiClient.ajax pour toutes les routes : authentification native Jellyfin.
- Messages 401/403 explicites, bouton Réessayer et arrêt des requêtes périodiques après refus de session.
- Aucun changement des droits administrateur ni des données existantes.

## Correctif 0.2.1 DEV
- Contrat JSON du plugin explicite, indépendant de la configuration de sérialisation Jellyfin.
- Normalisation des listes et dictionnaires, y compris anciennes configurations nulles et propriétés PascalCase.
- Aucun effacement de la configuration existante ni des résultats d'analyse.
- Test de régression du chargement du tableau de bord.

## Version 0.2.0 DEV
- Gestion des collections : inventaire, correspondances par identifiant TMDb/nom/contenu, sélection par média, simulation avec jeton à durée limitée, vérification des changements concurrents, historique.
- Collections personnalisées ou verrouillées protégées. Seules les collections gérées par le plugin ou identifiées exactement par TMDb sont modifiables. Retraits interdits si la référence externe est partielle (sauf thèmes, à validation explicite).
- Historique : restauration des appartenances si l’état courant correspond encore à celui enregistré ; annulation d'une création via suppression de l’entité collection sans suppression de fichiers. Vérifier les opérations interrompues dans Jellyfin. Pas de suppression/fusion destructive de doublons ; les doublons sont signalés et les sources sont conservées.
- Thèmes locaux : critères séparés par point-virgule, ET/OU, exclusions, recherche dans noms/synopsis/tags/genres/studios/personnes, presets modifiables et recherche manuelle de médias. Critères conservés, résultats recalculés à la demande. TMDb propose des films/séries non trouvés localement, résultats bornés et non exhaustifs ; pas d'IA ni de génération de description. Recherche distante par personnes (films), mots-clés et titre ; recherche de genre/studio locale uniquement.
- Lien Media Support (contrat v1), confirmation distincte. Aucune tâche planifiée.
- La création/modification utilise ICollectionManager natif. Aucune modification pendant l'analyse ou la recherche.

## Installation
1. Arrêter Jellyfin.
2. Créer le dossier `CollectionCompleter_0.8.2.0` dans le dossier `plugins` du serveur (installation service : `%ProgramData%\Jellyfin\Server\plugins` ; installation directe : `%LocalAppData%\jellyfin\plugins`).
3. Décompresser le ZIP TEST dans ce dossier : DLL et meta.json.
4. Redémarrer Jellyfin. Ouvrir le tableau de bord administrateur > Collection Completer (ou Plugins > Collection Completer). Actualiser le navigateur si nécessaire.
5. Configuration : enregistrer le **jeton de lecture API TMDb (Bearer)** depuis https://www.themoviedb.org/settings/api. Ce n'est pas la simple clé API v3. Tester la connexion. AniList ne nécessite pas de clé.
6. Cliquer sur Analyser. La première analyse peut durer longtemps selon le nombre de films et de saisons. Aucune tâche planifiée.

## Fonctionnement
- Les sagas TMDb sont détectées à partir de deux films identifiés distincts possédés. Les séries présentes sont recensées indépendamment.
- Les univers ne sont activés qu’après validation de leur fiche. Les propositions nécessitent au moins deux œuvres locales identifiées ; elles sont informatives et non exhaustives.
- Les associations de collections Jellyfin héritées restent en lecture seule. Les livres figurent dans les fiches univers, jamais dans les statistiques globales par épisode/film.
- La complétude est calculée sur les références sorties et identifiées ; les dates futures, annulées, inconnues ou annoncées sont exclues. Les spéciaux sont séparés et optionnellement comptés. Un contenu présent dans plusieurs groupes est dédupliqué dans le score par contenu.
- Pour les films : salle France, puis salle pays de production/origine selon données TMDb, puis date numérique disponible. La date de plateforme n'est pas garantie par TMDb. Aucun accès à une plateforme réelle. Pour les séries, date déclarée par TMDb.
- Les dates inconnues restent « À vérifier ». Une date de diffusion n'est pas une garantie de disponibilité physique ou streaming. Les épisodes à venir sans statut fiable ne sont pas supposés annoncés.
- Pour les ordres alternatifs, correspondance par ID épisode TMDb uniquement lorsque disponible ; sinon état « À vérifier ». Cette version n'exploite pas l'ordre DVD/TVDB ni la numérotation absolue par un fournisseur externe.
- AniList : relations directes, uniquement avec identifiants locaux AniList/MAL explicites et au moins deux œuvres correspondantes. Les groupes AniList sont informatifs, hors score global afin d'éviter les doublons TMDb/AniList. Pas de scraping. Pas d'API IMDb, TVDB, AniDB dans 0.1.0.
- Exclusions par élément ou groupe ; ignorer un groupe ne supprime pas automatiquement les éléments lorsqu'ils appartiennent à un autre groupe non ignoré. Ignorer une série par son identifiant retire aussi ses épisodes des univers. Réintégration disponible.
- Les résultats et la configuration sont conservés dans le répertoire de données serveur `collection-completer`. Le jeton est conservé côté serveur dans settings.json, à protéger par les permissions du système ; il n'est pas renvoyé par les endpoints GET ni exporté.
- L'analyse complète rafraîchit les données ; mémoire de réponses partagée le temps de l'analyse pour dédupliquer les requêtes. Arrêt et reprise (réutilisation des réponses déjà obtenues dans le même processus serveur). En cas de redémarrage, repartir d'une analyse complète ; dernier résultat valide conservé.
- Toutes les routes de données sont protégées par la politique Jellyfin RequiresElevation. La page statique ne contient aucune donnée serveur.

## Compilation
```powershell
dotnet build -c Release
```
Le projet cible les packages Jellyfin.Controller/Jellyfin.Model 12.4.0. Le script JS est le fichier source ; il est également intégré dans index.html pour chargement par la page native. Après une modification de index.js, recopier son contenu dans le bloc script d'index.html avant compilation.

## Tests
```
node tests/metrics.test.js
node tests/auth.test.js
```
Compilation et tests synthétiques du calcul effectués. Pas de test d'intégration sur une instance Jellyfin réelle, ni de requête avec un jeton TMDb réel. Vérifier le chargement de la page, les permissions admin, les résultats sur quelques sagas et séries connues, puis comparer les résultats à la bibliothèque.

Sources : https://developer.themoviedb.org/ et https://docs.anilist.co/.
Ce produit utilise l'API TMDb mais n'est ni approuvé ni certifié par TMDb.



