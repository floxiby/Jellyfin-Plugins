# [Dragon] Server Branding 1.0.0 - RELEASE
Plugin pour Jellyfin 12.4.0 / .NET 10. Personnalisation de la connexion native.

## Mise à jour depuis les versions précédentes
1. Installer la version 1.0.0.0 et redémarrer Jellyfin.
2. Ouvrir Tableau de bord > Plugins > Server Branding > Paramètres.
3. Les réglages déjà enregistrés sont conservés. Le mode compact des actions secondaires est activé par défaut ; décocher ce réglage pour retrouver les boutons pleine largeur. Si vous venez de la 0.5.0, il n’est pas nécessaire de réappliquer le thème déjà actif. Pour les anciennes révisions du CSS, suivre le diagnostic et cliquer sur **Appliquer et activer** si nécessaire.
4. Tester en navigation privée, en conservant une session administrateur ouverte.

## Sources des images
Deux listes indépendantes. Les configurations existantes sont migrées depuis les options ShowLogo et ShowBackground. Aucun ordre de priorité.
- Logo : Custom Logo, import, copie Web, URL Web directe, aucune image.
- Arrière-plan : Slogan Jellyfin, import, copie Web, URL Web directe, aucune image. Couleur de fond configurable.
- Import : PNG, JPG, WebP. Le navigateur limite l'entrée à 15 Mo, redimensionne et réencode l'image (logo jusqu'à 800 px, fond jusqu'à 1920 px). Les copies finales sont limitées par le serveur à 1 Mo pour le logo et 3 Mo pour le fond. Le serveur vérifie le format et l'encodage.
- Copie Web : saisissez l'URL HTTPS puis Télécharger / actualiser. La requête est réalisée par le navigateur administrateur, sans identifiants ; pas de téléchargement serveur ni de proxy permettant un accès réseau arbitraire. Certains hébergeurs imposent CORS ou des redirections : utiliser alors l'import manuel. Un échec garde la copie précédente.
- URL directe : HTTPS uniquement, elle est chargée par le navigateur de chaque utilisateur. Un hébergeur externe peut connaître son adresse IP. Si l'image est inaccessible, le logo reste visuellement vide (l'emplacement peut subsister) ou le fond uni reste visible. Aucun mécanisme de cascade ou d'actualisation automatique.
- Les images sont conservées dans la configuration persistante du plugin. Seule la source sélectionnée est intégrée au CSS public de Jellyfin, y compris les images encodées. Ne sélectionner que des images destinées à être publiques sur la page de connexion. Ceci augmente la taille du CSS ; la compression et les limites bornent ce coût.
- Les images importées et les copies Web restent stockées lors des changements de source ; cliquer sur Supprimer puis Appliquer pour les supprimer. Le retour aux réglages d’origine conserve ces fichiers.
- Aperçu des images importées, téléchargées et contrôle manuel des URL directes. Les sources natives utilisent le diagnostic existant.

## Version stable 1.0.0
- Première RELEASE, basée sur la version 0.5.0 validée sur le serveur utilisateur.
- Même GUID, DLL, configuration XML, format d’export et CSS v6. Préfixe [Dragon] dans le nom catalogue et le nom du plugin.
- Tests automatisés du générateur, sauvegarde et restauration, migration, aperçu et défilement.

## Nouveautés 0.5.0
- Aperçu persistant pendant le défilement jusque dans les derniers réglages, y compris dans un conteneur défilant Jellyfin. Il s’adapte à la place disponible ; le bouton Masquer/Afficher libère de l’espace sur un écran étroit.
- Modèles et import/export regroupés avec les réglages. Le volet d’aperçu ne contient que les commandes visuelles.
- Redimensionnement et défilement traités séparément du rendu CSS : les images et les styles ne sont pas reconstruits pendant le défilement. Les mêmes sources et le même CSS de connexion v6 sont conservés.

## Correctifs 0.4.1
- Le chargement des réglages ne dépend plus de la vérification du CSS ni de l’aperçu. Les délais de lecture sont bornés et les deux composants peuvent être relancés en cas d’échec.
- Les réglages existants et la révision du CSS v6 restent inchangés.

## Nouveautés 0.4.0
- Aperçu en temps réel à partir du même modèle CSS que le thème réel. Iframe isolée sans scripts ni authentification ; le formulaire n’est pas interactif. Les dimensions simulées sont 1440 × 900 (ordinateur), 834 × 1112 (tablette) et 390 × 844 (smartphone), redimensionnées à l’écran sans modifier le viewport simulé.
- Trois modèles : minimaliste, cinématographique et verre dépoli. Ils modifient seulement l’apparence (couleurs, disposition, dimensions, luminosité et animation) sans écraser les sources, images, titre ni texte de bienvenue.
- Export JSON versionné contenant les réglages et images importées/copies Web. L’état d’activation est exclu. Ne partagez pas un export contenant des images ou URL privées.
- Import JSON avec contrôle de taille, de type, des plages et des URL HTTPS, et vérification des images. Aucun enregistrement automatique ; un fichier invalide est refusé sans modifier les réglages. Les URL directes ne sont chargées dans l’aperçu qu’après « Vérifier l’image ».
- Les sources natives utilisent le logo Custom Logo détecté et le fond de démarrage lorsqu’il est disponible dans le navigateur. Les styles tiers et les variations du client ne sont pas reproduits à l’identique.
- Configuration existante conservée ; le marqueur CSS passe à v6 pour signaler la mise à jour.

## Nouveautés 0.3.0
- Mobile, tablette et écran court : marges réduites, hauteur du logo limitée à 70 px sur les fenêtres courtes, défilement du formulaire sans défilement horizontal, zones tactiles plus grandes et prise en compte des zones de sécurité.
- Présentation des messages natifs d’erreur (alertes, champs invalides et dialogues présents sur la connexion). Aucun message n’est inventé ; le plugin ne masque pas les erreurs.
- Mode compact des actions secondaires, activé par défaut et désactivable dans les paramètres. Les actions natives restent visibles, dans l’ordre natif et accessibles au clavier, même lorsqu’une autre action est désactivée par Jellyfin. Un véritable accordéon repliable nécessiterait de modifier le DOM de la connexion : il n’est pas introduit par ce plugin CSS uniquement.
- Anneau de focus clavier à deux contrastes, amélioration des bordures et de la lisibilité, respect du mode de contraste forcé et des animations réduites.
- Même GUID, même configuration, migration du bloc CSS de révision v3/v4 à v5. Aucun changement de l’authentification.

## Réglages hérités de la 0.2.0

| Réglage | Plage / choix | Valeur par défaut |
| --- | --- | --- |
| Hauteur du logo | 48 à 180 px | 88 px |
| Luminosité du fond | 30 à 130 % | 100 % |
| Flou du fond | 0 à 20 px | 0 px |
| Position du formulaire | Gauche / Centre / Droite | Centre |
| Largeur maximale du formulaire | 340 à 620 px | 430 px |
| Arrondi du cadre | 0 à 40 px | 22 px |
| Texte de bienvenue | Texte natif, personnalisé (120 caractères max.) ou masqué | Texte natif |
| Animation d'apparition | Activable / désactivable | Désactivée |

Les positions latérales sont recentrées automatiquement à 720 px ou moins. Le cadre s'adapte à l'écran ; pour les écrans de 520 px ou moins, son arrondi est réduit de 5 px (minimum 0). L'animation respecte la préférence de réduction des animations du navigateur. Les effets de flou/luminosité reposent sur la prise en charge CSS de backdrop-filter par le client et s'appliquent uniquement derrière la connexion, pas au contenu du formulaire ni aux autres pages. Sur les navigateurs qui ne les prennent pas en charge, le fond et le voile d'origine restent visibles.
Le texte personnalisé remplace visuellement le titre natif des vues de connexion manuelle et de sélection de comptes. Le titre natif reste dans le HTML ; aucune erreur, instruction d'authentification ou logique de connexion n'est modifiée. Si le texte personnalisé est vide, le libellé traduit par Jellyfin est utilisé. Ce message est distinct du message d'avertissement de l'onglet Slogan, qui reste intact.
Aucun JavaScript n'est exécuté sur la page de connexion par Server Branding. L’éditeur visuel fonctionne uniquement dans les paramètres administrateur ; aucun script de connexion n’est ajouté.

## Installation manuelle Windows
1. Garder une session d'administration ouverte dans le navigateur. Sauvegarder le fichier branding.xml du serveur ou le CSS personnalisé actuel.
2. Arrêter Jellyfin.
3. Créer le dossier `C:\ProgramData\Jellyfin\Server\plugins\ServerBranding_1.0.0.0` (adapter si les données du serveur sont ailleurs).
4. Extraire l'archive binaire dans ce dossier. Le DLL, meta.json et image.png doivent être directement dans le dossier. Éviter de garder deux versions actives.
5. Redémarrer Jellyfin. Ouvrir les paramètres du plugin et cliquer sur **Appliquer et activer**.
6. Tester dans un autre navigateur ou en navigation privée.

## Connexion et Bonfire
Jellyfin affiche sa mosaïque de comptes si des comptes sont publiquement visibles. Server Branding ne modifie pas cette logique.
Pour n'afficher que le formulaire manuel, utiliser l'option native de masquage de chaque compte sur les écrans de connexion. Les comptes restent soumis aux règles de Jellyfin.
Les états natifs sont préservés (connexion manuelle, mosaïque, annulation, Quick Connect si activé, récupération du mot de passe, changement de serveur si disponible et mémorisation). Le sélecteur Bonfire n'est pas modifié.
Le thème cible uniquement la page web native `#loginPage`, pas les clients qui ne chargent pas le CSS du serveur.

## Sécurité et réversibilité
L'API native administrateur gère les réglages. Le plugin enregistre uniquement son bloc CSS dans la configuration Jellyfin. Aucun fournisseur d’authentification, endpoint propre, script de connexion, accès aux mots de passe ou manipulation des tokens. Les URL directes et les copies Web sont facultatives et explicitement configurées.
Le message, l'image de démarrage et le CSS existants sont conservés ; les marqueurs mal formés ou multiples provoquent un refus de modification.
Pour retirer le thème, cliquer sur **Désactiver la personnalisation** avant de retirer le plugin. Le désinstallateur tente également de retirer son bloc. Si nécessaire, supprimer uniquement le bloc inclus entre `/* Server Branding: BEGIN */` et `/* Server Branding: END */` dans le CSS de Jellyfin et enregistrer. Éviter les modifications administratives concurrentes du CSS pendant l'enregistrement.
En cas de blocage, arrêter Jellyfin et rétablir la sauvegarde de branding.xml. Les autres règles CSS du serveur et les versions de Custom Logo qui n'exposent pas la variable attendue peuvent influencer le résultat.

## Vérification de la version stable
- Les tests du générateur couvrent la migration du CSS v3, les valeurs existantes, le mode compact, le thème désactivé et les validations de la 0.2.0.
- Les tests Chromium utilisent une structure représentative de Jellyfin et vérifient les petits écrans, erreurs natives simulées, focus, modes secondaires, états natifs et réglages administrateur simulés.
- Se reporter à Tests/RESULTATS.txt pour les vérifications réellement exécutées. Aucun test sur un serveur Jellyfin complet, ni avec les instances réelles de Custom Logo et Bonfire.

## Construire
Avec le SDK .NET 10 installé, compiler et exécuter les tests du générateur via les commandes suivantes. Le workflow GitHub Actions complète ces vérifications avec Chromium et produit le ZIP de distribution. Vérifier ensuite la connexion réelle.

```bash
dotnet build Jellyfin.Plugin.ServerBranding.csproj -c Release
dotnet run --project Tests/Tests.csproj -c Release -- ./preview.css ./disabled.css ./custom.css ./left.css ./standard.css
```
Le dossier binaire contient uniquement le DLL à installer, avec manifest local, image du catalogue et guide. Aucun DLL Jellyfin n'est redistribué.

## Sources de référence
- Jellyfin CSS Customization : https://jellyfin.org/docs/general/clients/css-customization/
- Fonds natifs : https://github.com/jellyfin/jellyfin-web/blob/v12.4/src/scripts/autoBackdrops.js
- Custom Logo : https://github.com/WimWamWom/jellyfin-plugin-custom-logo/blob/main/Jellyfin.Plugin.CustomLogo/Injection/CustomCssBuilder.cs
