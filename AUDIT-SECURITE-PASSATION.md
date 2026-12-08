# Passation — audit de sécurité du 2026-12-08

Branche : `security/audit-2026-12-08`. Créée par une session Claude à la demande de Momo.
Vue d'ensemble : projet Claude « GITHUB HEIPHAISTOS », docs `claude/audit-securite-github-2026-12-08.md` (section 4 bis) et `claude/passation-corrections-securite.md`.

**Rien n'a été exécuté ni testé** (seule la syntaxe a été vérifiée). Avant de fusionner : tests + build. Supprimer ce fichier avant la fusion.

## Fait sur cette branche
- `.github/workflows/release.yml` : `github.ref_name` passe par la variable d'environnement `REF_NAME` au lieu d'être interpolé dans les commandes PowerShell (4 occurrences).

## Reste à faire
- Valider le workflow sur un tag de préversion (ex. `v0.0.0-test`) avant la prochaine vraie release.
- Ajouter `SECURITY.md` et `.github/dependabot.yml` (github-actions).
