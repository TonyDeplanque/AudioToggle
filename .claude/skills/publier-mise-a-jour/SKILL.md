---
name: publier-mise-a-jour
description: Publie une nouvelle version (mise à jour) d'AudioToggle sur GitHub — choix du numéro de version, mise à jour d'AssemblyVersion dans src\AssemblyInfo.cs, commit, tag via release.cmd, suivi du workflow GitHub Actions qui fabrique l'installateur, vérification de la release. Utilise ce skill dès que l'utilisateur veut sortir, publier, livrer ou « pousser » une nouvelle version / maj / mise à jour / release d'AudioToggle (« fais une nouvelle maj », « publie la 1.0.4 », « envoie ça aux PC installés », « sors une version avec ce correctif »), y compris juste après avoir modifié le code et qu'il veut que les AudioToggle installés le reçoivent.
---

# Publier une mise à jour d'AudioToggle

AudioToggle se met à jour tout seul : chaque AudioToggle installé interroge une fois par jour
la dernière release du dépôt **public** `TonyDeplanque/AudioToggle` et propose de l'installer si
son numéro est plus grand que le sien. Publier une version, c'est donc envoyer un tag `vX.Y.Z` :
le workflow `.github/workflows/release.yml` compile l'app, fabrique l'installateur Inno Setup
(`installer/AudioToggle.iss`) et crée la release avec `AudioToggle-Setup-X.Y.Z.exe`.

Le numéro de version n'existe qu'à un seul endroit : `AssemblyVersion` dans
`src\AssemblyInfo.cs`. `tools\get-version.ps1` le lit pour `release.cmd` et le workflow, qui
refuse un tag qui ne correspond pas.

L'utilisateur parle français et n'est pas développeur : explique chaque étape en mots simples,
sans jargon (dis « version », « mise à jour », « enregistrer les changements » plutôt que
« tag », « semver », « commit » quand c'est possible).

## Pourquoi demander confirmation avant d'envoyer

Une release est publique et irréversible en pratique : dès qu'elle existe, les AudioToggle
installés vont proposer de l'installer. Avant l'étape « Publier », montre à l'utilisateur le
numéro choisi et le texte des nouveautés, et attends son accord, sauf s'il a déjà donné les deux
lui-même dans sa demande (« publie la 1.0.4 avec le correctif du casque »).

## Étapes

### 1. Vérifier l'état du projet

Dans `D:\Projects\AudioToggle` :

```bash
git status --short
git fetch -q origin && git status -sb | head -1     # doit être à jour avec origin/main
git describe --tags --abbrev=0                       # dernière version publiée
git log --oneline $(git describe --tags --abbrev=0)..HEAD
gh auth status
git config user.email                                # doit finir par @users.noreply.github.com
```

- Le dépôt est public : l'e-mail des commits doit rester l'adresse masquée GitHub
  (`…+TonyDeplanque@users.noreply.github.com`, réglée dans la config locale du dépôt). Si ce
  n'est pas le cas, arrête-toi et signale-le plutôt que de publier l'adresse personnelle.
- Des modifications non enregistrées sont en général justement ce qu'il veut publier :
  résume-les-lui en une phrase. Elles seront incluses dans le commit de version (étape 4).
- S'il n'y a **aucun** changement depuis la dernière version, dis-le : une release vide ferait
  installer une mise à jour qui n'apporte rien. Ne continue que s'il le confirme.

### 2. Compiler pour vérifier que le code est bon

```powershell
& .\build.cmd
```

Si la compilation échoue, corrige d'abord (ou explique le problème) : le workflow échouerait de
la même façon. `AudioToggle.exe`, `AudioToggleTest.exe` et `dist/` sont ignorés par git, ne les
ajoute pas.

Ne lance jamais `AudioToggle.exe` sans argument pour tester : s'il tourne déjà sur le PC, ça
bascule la sortie audio de l'utilisateur. Pour vérifier, utilise la version de test
(`build.cmd test`, puis par exemple `AudioToggleTest.exe --list` ou `--check-update`).

### 3. Choisir le numéro et le texte des nouveautés

Numéro : part de la dernière version (`git describe --tags --abbrev=0`) :
- correctif, petit ajustement → dernier chiffre (1.0.3 → 1.0.4) ;
- nouvelle fonction visible → chiffre du milieu (1.0.4 → 1.1.0) ;
- changement majeur (rare) → premier chiffre.

Si l'utilisateur a donné un numéro, prends-le (il doit être plus grand que la dernière version,
sinon les AudioToggle installés l'ignoreront).

Texte des nouveautés : une ou deux phrases en français, écrites pour l'utilisateur de l'app
(ce qui change pour lui), à partir des commits depuis la dernière version. Il s'affiche dans la
fenêtre « mise à jour disponible » et sur la page de la release. Il passe sur une ligne de
commande `cmd` : pas de guillemets droits `"` ni de `%` dedans.

Montre le numéro et le texte, et attends son accord (voir plus haut).

### 4. Appliquer le numéro et enregistrer

Remplace la ligne dans `src\AssemblyInfo.cs` (quatre nombres, le dernier toujours 0) :

```csharp
[assembly: System.Reflection.AssemblyVersion("X.Y.Z.0")]
```

Recompile (`build.cmd`) pour vérifier, puis un seul commit avec tout ce qui est publié. Le dépôt
est **public** : n'ajoute que des fichiers que tu as identifiés.

```bash
git status --short     # « ?? » = fichier nouveau, pas encore suivi
git add -u             # fichiers déjà suivis, modifiés ou supprimés
git add src/Nouveau.cs # chaque fichier nouveau qui fait partie du code, nommément
git commit -m "Version X.Y.Z : <résumé court>" -m "<détails éventuels>"
```

N'utilise pas `git add -A` : un brouillon, une capture ou un fichier de test qui traîne dans le
dossier deviendrait public. En cas de doute sur un fichier nouveau, demande à l'utilisateur.

Termine le message par la ligne d'attribution demandée par les consignes de la session en cours
(`Co-Authored-By: …`), si elles en donnent une.

### 5. Publier

Depuis l'outil PowerShell, dans le dossier du projet :

```powershell
& .\release.cmd "Texte des nouveautés"
```

`release.cmd` relit la version dans `src\AssemblyInfo.cs`, refuse s'il reste des modifications
non enregistrées ou si la version existe déjà **sur GitHub**, envoie `main`, puis crée le tag
annoté `vX.Y.Z` (son message devient le texte de la release) et l'envoie. Si l'envoi du tag
échoue, il le supprime en local : on peut relancer `release.cmd` tel quel.

### 6. Suivre la fabrication sur GitHub

GitHub met quelques secondes à créer l'exécution du workflow. Filtre toujours sur le tag
(`--branch vX.Y.Z`) : sans ce filtre, tu risques de suivre l'exécution de la version
précédente, déjà réussie, et d'annoncer un succès à tort.

Attends qu'elle apparaisse. Le `sleep` au premier plan est bloqué dans l'app Claude : lance
cette boucle avec l'outil **Monitor** (ou en arrière-plan), pas directement :

```bash
until gh run list --workflow release.yml --branch vX.Y.Z --limit 1 --json databaseId --jq '.[0].databaseId' | grep -q .; do sleep 3; done
```

Puis suis-la jusqu'au bout :

```bash
id=$(gh run list --workflow release.yml --branch vX.Y.Z --limit 1 --json databaseId --jq '.[0].databaseId')
gh run watch $id --exit-status --interval 10 > /dev/null; echo "exit=$?"
```

Ça prend environ 30 secondes. En cas d'échec :

```bash
gh run view $id --log-failed | tail -40
```

Corrige la cause, puis recommence proprement avec le **même** numéro : la release n'est créée
qu'à la toute dernière étape du workflow, donc il suffit de retirer le tag.

```bash
gh release delete vX.Y.Z --cleanup-tag -y 2>/dev/null   # seulement si une release partielle existe
git push origin :refs/tags/vX.Y.Z
git tag -d vX.Y.Z
# corriger, commit, puis relancer release.cmd
```

### 7. Vérifier la release

```bash
gh api repos/TonyDeplanque/AudioToggle/releases/latest \
  --jq '{tag: .tag_name, notes: .body, assets: [.assets[] | {name, size, digest}]}'
```

Attendu : `tag` = `vX.Y.Z`, le texte des nouveautés, et un seul fichier
`AudioToggle-Setup-X.Y.Z.exe` avec un `digest` `sha256:…` (l'app s'en sert pour vérifier le
téléchargement).

### 8. Expliquer la suite à l'utilisateur

- Son AudioToggle proposera la mise à jour dans les 24 h, ou tout de suite avec clic droit sur
  l'icône › **Mises à jour** › **Rechercher une mise à jour**. GitHub garde sa réponse en cache
  environ une minute : juste après la publication, l'app peut encore voir l'ancienne version.
- Le lien de la release : `https://github.com/TonyDeplanque/AudioToggle/releases/tag/vX.Y.Z`.

## Si tu dois installer ou tester l'installateur toi-même

Ne lance jamais un installateur (ni `unins000.exe`) depuis les outils Bash/PowerShell de Claude :
ils tournent dans une bulle privée, et l'inscription dans « Applications installées » et le
raccourci du menu Démarrer y restent invisibles pour Windows. Passe par `run_in_terminal`, qui
utilise le vrai terminal de l'utilisateur, et vérifie l'état réel depuis ce terminal aussi :

```powershell
gh release download vX.Y.Z --repo TonyDeplanque/AudioToggle --pattern AudioToggle-Setup-X.Y.Z.exe --dir D:\Projects\AudioToggle\dist --clobber; & D:\Projects\AudioToggle\dist\AudioToggle-Setup-X.Y.Z.exe /SILENT /NORESTART
```

L'installateur ferme lui-même AudioToggle (commande `--quit`) avant de remplacer l'exe, puis le
relance.
