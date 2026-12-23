# Jellyfin Plugins — floxiby

Catalogue de distribution des plugins Jellyfin du Sanctuaire du Dragon. Les dépôts de code source restent indépendants.

## Ajouter à Jellyfin

Dans **Tableau de bord → Plugins → Dépôts**, ajouter le catalogue souhaité :

| Canal | URL |
| --- | --- |
| RELEASE (versions approuvées) | https://raw.githubusercontent.com/floxiby/Jellyfin-Plugins/main/manifest.json |
| DEV (dernières versions et versions RELEASE) | https://raw.githubusercontent.com/floxiby/Jellyfin-Plugins/main/manifest-dev.json |

Utiliser de préférence un seul de ces deux canaux à la fois sur un serveur. Le canal DEV peut proposer des mises à jour non encore validées en utilisation réelle. Un redémarrage peut être requis ; désactiver DEV ne rétrograde pas automatiquement un plugin déjà installé.

## Versions initiales

| Plugin | DEV | RELEASE |
| --- | --- | --- |
| Collection Shuffle | 1.0.0 | — |
| Hover Preview | 1.2.0 | 1.1.0 |
| Library Quality | 1.0.1 | 1.0.0 |
| Media Support | 1.0.0 | 0.6.1 |
| Studio Collections | 1.2.0 | 1.1.0 |
| Watch Control | 1.0.0 | 1.0.0 |
| Watch Finder | 1.1.0 | 0.1.4 |
| Watching Wrapped | 0.1.10 | 0.1.10 |

Les packages ciblent Jellyfin 12.4.0.0 (ABI), conformément aux métadonnées de leurs versions. Certaines fonctionnalités nécessitent JavaScript Injector, Plugin Pages ou Home Screen Sections selon le plugin.

## Gestion des versions

- `manifest.json` : seulement les versions explicitement approuvées pour RELEASE.
- `manifest-dev.json` : versions DEV les plus récentes et versions RELEASE de repli.
- Les archives déjà présentes dans une release de leur dépôt source sont référencées par URL ; les archives de test pas encore publiées sont hébergées ici dans `packages/<plugin>/<version>/`, sans recompilation.
- Les archives sont conservées à l'identique ; ne jamais remplacer le contenu d'une version déjà publiée. Les versions de Jellyfin sont indiquées sous forme numérique à quatre composants.
- Le champ `checksum` de chaque entrée est le MD5 de l'archive pour Jellyfin. `checksums.json` enregistre en plus les SHA-256 des archives hébergées dans ce dépôt.
- La promotion vers RELEASE consiste à ajouter l'entrée exacte DEV validée au manifeste RELEASE, sans reconstruire ni modifier le ZIP. Une nouvelle version doit d'abord être vérifiée et testée.
- Les versions approuvées peuvent conserver le suffixe TEST dans leur nom de fichier d'origine ; il ne détermine pas leur canal.

Les versions incorporées initialement dans le catalogue RELEASE ont été sélectionnées par le mainteneur. Cette sélection ne modifie pas le statut des releases dans les dépôts source.
