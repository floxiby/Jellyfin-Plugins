# Dragon — Jellyfin Plugins

Catalogue commun de distribution des plugins Jellyfin du Sanctuaire du Dragon.

## Ajouter à Jellyfin

Dans **Tableau de bord → Plugins → Dépôts**, conserver un seul dépôt :

- Nom : Dragon
- URL : https://raw.githubusercontent.com/floxiby/Jellyfin-Plugins/main/manifest.json

L'ancien manifeste DEV est retiré. Supprimer son URL de la configuration Jellyfin si elle était enregistrée. Le catalogue unique contient les versions de test et stables. Désactiver les mises à jour automatiques des plugins Dragon si l'on souhaite choisir manuellement une version stable : le numéro le plus élevé peut être une version DEV. Changer de version peut nécessiter un redémarrage ; un retour arrière peut nécessiter une configuration compatible ou une sauvegarde.

## Convention commune

- Nom affiché : `[Dragon] Nom du plugin`. Le nom doit être identique dans `manifest.json`, `meta.json` et la propriété `Plugin.Name` du code compilé (Jellyfin utilise cette dernière pour les plugins chargés). Conserver le GUID, le nom de DLL, le numéro de version prévu et les fichiers de configuration. Vérifier les trois noms avant chaque publication.
- RELEASE : `X.0.0.0` (X entier positif).
- DEV : versions intermédiaires, ex. `1.1.0.0`, `1.2.0.0`, puis `2.0.0.0` pour la prochaine RELEASE. Avant la première RELEASE, utiliser `0.x.y.z`.
- Chaque changelog indique `[RELEASE]` ou `[DEV]`. Les versions antérieures à la migration sont explicitement marquées `[RELEASE historique]` ou `[DEV historique]` selon leur canal d'origine ; leur numéro n'est pas modifié, même s'il ne suit pas la nouvelle règle.
- Ne jamais écraser une version publiée. Une nouvelle RELEASE doit être compilée avec son propre numéro de version, validée et testée avant publication.

## Versions au moment de la migration

| Plugin | Dernière disponible | Dernière RELEASE historique |
| --- | --- | --- |
| [Dragon] Avatar Sync | 0.1.0.0 | — |
| [Dragon] Collection Shuffle | 1.0.0.0 | — |
| [Dragon] Hover Preview | 1.2.0.0 | 1.1.0.0 |
| [Dragon] Library Quality | 1.1.0.0 | 1.0.0.0 |
| [Dragon] Media Support | 1.0.0.0 | 0.6.1.0 |
| [Dragon] Server Branding | 0.4.0.0 | — |
| [Dragon] Studio Collections | 1.2.0.0 | 1.1.0.0 |
| [Dragon] Watch Control | 1.0.0.0 | 1.0.0.0 |
| [Dragon] Watch Finder | 1.1.0.0 | 0.1.4.0 |
| [Dragon] Watching Wrapped | 0.1.10.0 | 0.1.10.0 |

## Publication

- Le fichier de référence est `manifest.json`, une entrée par GUID avec toutes les versions disponibles. Ne plus publier vers `manifest-dev.json`.
- Les archives sont conservées à l'identique. Les anciennes archives hébergées dans des releases des dépôts individuels restent référencées ; ces dépôts ne doivent pas être supprimés tant que leurs archives n'ont pas été migrées.
- Les nouveaux packages sont hébergés dans `packages/<plugin>/<version>/`. Le checksum du manifeste est le MD5 de l'archive ; `checksums.json` conserve aussi les SHA-256 des fichiers hébergés ici.
- Mettre à jour le catalogue par GUID et ajouter la nouvelle version sans supprimer les anciennes. Préserver les logos carrés originaux du dossier `images/`. Pour le catalogue, utiliser les bandeaux `images/banners/<plugin>-banner.png` (1600 × 500 px, logo original centré et fond violet sombre). Dans chaque ZIP, inclure le bandeau officiel (et non le logo carré), puis renseigner `imagePath` dans `meta.json` avec le nom relatif exact du fichier embarqué, de préférence `thumb.png`. Vérifier que l'image référencée est identique au bandeau du catalogue (1600 × 500 px). Une correction exceptionnelle de présentation à version identique utilise un nouveau fichier ZIP suffixé `-banner-fix`, avec nouveaux checksums, en conservant l'archive précédente et les DLL à l'identique.
- L'ancien workflow Library Quality, lié à une révision historique, est manuel et refuse de republier une version existante.
- Vérifier l'ABI Jellyfin cible et les dépendances avant chaque publication.

Les versions historiques non corrigées conservent leurs métadonnées et noms internes d'origine. Les archives `-branding-fix` corrigent exceptionnellement le nom dans `meta.json` et l'unique constante de `Plugin.Name` dans la DLL existante, sans modification de version, d'identité d'assembly, d'autres instructions IL ou de ressources embarquées. Les archives précédentes restent disponibles. Pour toute nouvelle compilation, appliquer le nom préfixé directement dans les sources.
