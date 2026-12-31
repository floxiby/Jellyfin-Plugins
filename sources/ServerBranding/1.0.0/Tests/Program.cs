using Jellyfin.Plugin.ServerBranding;
using Jellyfin.Plugin.ServerBranding.Configuration;

static void Require(bool expected, string title)
{
    if (!expected) throw new Exception("ÉCHEC: " + title);
    Console.WriteLine("OK: " + title);
}
static void Reject(Action action, string title)
{
    try { action(); } catch (ArgumentException) { Console.WriteLine("OK: " + title); return; }
      catch (InvalidOperationException) { Console.WriteLine("OK: " + title); return; }
    throw new Exception("ÉCHEC: " + title);
}
Require(typeof(ManagedCss).Assembly.GetName().Version == new Version(1,0,0,0), "version réelle de la DLL : 1.0.0.0");
var disabled = new PluginConfiguration();
var active = new PluginConfiguration { Enabled = true };
string existing = "/* Règle préexistante */\n.skinHeader { background: #373737; }\n";
var applied = ManagedCss.Build(existing, active);
Require(applied.StartsWith(existing, StringComparison.Ordinal), "CSS existant conservé octet pour octet");
Require(applied.Contains("var(--customlogo-image, none)"), "logo issu directement de Custom Logo");
Require(applied.Contains("background-color: transparent !important"), "fond natif Jellyfin non masqué");
Require(!applied.Contains("data:image/"), "aucune illustration intégrée");
Require(applied.Contains(ManagedCss.StyleRevision), "marqueur de migration");
var oldCss = existing + "\n" + ManagedCss.Start + "\n#loginPage {background-image:url(data:image/webp;base64,OLD)}\n" + ManagedCss.End + "\n";
Require(ManagedCss.Build(oldCss, active) == applied, "migration CSS 0.1.0 vers 0.1.1 sans conserver les images anciennes");
Require(!System.Text.RegularExpressions.Regex.IsMatch(applied, "__[A-Z_]+__"), "modèle CSS entièrement résolu");
var oldV2 = existing + "\n" + ManagedCss.Start + "\n/* Server Branding: CSS v2 */\n#loginPage {color:white}\n" + ManagedCss.End + "\n";
Require(ManagedCss.Build(oldV2, active) == applied, "migration CSS 0.1.1 vers 0.3.0");
var oldV5 = existing + "\n" + ManagedCss.Start + "\n/* Server Branding: CSS v5 */\n#loginPage {color:white}\n" + ManagedCss.End + "\n";
Require(ManagedCss.Build(oldV5, active) == applied, "migration CSS 0.3.0 vers 0.4.0");
var oldV3 = existing + "\n" + ManagedCss.Start + "\n/* Server Branding: CSS v3 */\n#loginPage {color:white}\n" + ManagedCss.End + "\n";
Require(ManagedCss.Build(oldV3, active) == applied, "migration CSS 0.2.0 vers 0.3.0");
Require(applied.Contains("display: inline-flex;") && applied.Contains(".btnQuick:not(.hide):not([hidden])"), "actions secondaires compactes sans changer leur visibilité native");
var standardActions = ManagedCss.Build("", new PluginConfiguration { Enabled=true, CompactSecondaryActions=false });
Require(!standardActions.Contains(".btnQuick:not(.hide):not([hidden])"), "mode compact désactivable");
Require(applied.Contains("aria-invalid") && applied.Contains("role=\"alertdialog\"") && applied.Contains("forced-colors"), "ergonomie et présentation des erreurs");
var serializer = new System.Xml.Serialization.XmlSerializer(typeof(PluginConfiguration));
using var oldXml = new StringReader("<PluginConfiguration><Enabled>true</Enabled><Title>Ancien titre</Title><Accent>#123456</Accent><PanelOpacity>89</PanelOpacity></PluginConfiguration>");
var migrated = (PluginConfiguration)serializer.Deserialize(oldXml)!;
Require(migrated.Enabled && migrated.Title == "Ancien titre" && migrated.Accent == "#123456" && migrated.PanelOpacity == 89, "migration configuration XML 0.1.1 : valeurs existantes");
Require(migrated.LogoHeight == 88 && migrated.PanelWidth == 430 && migrated.PanelRadius == 22 && migrated.PanelAlignment == "center" && migrated.BackgroundBrightness == 100 && migrated.BackgroundBlur == 0 && migrated.ShowWelcome && migrated.WelcomeText == "" && !migrated.EntranceAnimation && migrated.CompactSecondaryActions, "migration XML : nouveaux réglages neutres");
Require(applied == ManagedCss.Build(applied, active), "application idempotente");
Require(ManagedCss.Build(applied, disabled) == existing, "désactivation restaure exactement le CSS précédent");
Require(ManagedCss.Build(existing, disabled) == existing, "désactivation sans bloc est neutre");
Require(ManagedCss.Build(applied + "\n/* ajouté ensuite */", disabled) == existing + "\n/* ajouté ensuite */", "CSS ajouté ultérieurement conservé");
Require(ManagedCss.Remove(ManagedCss.Build(null, active)) == "", "installation sans CSS existant");
Reject(() => ManagedCss.Remove(ManagedCss.Start), "marqueur incomplet refusé");
Reject(() => ManagedCss.Remove(applied + applied), "blocs multiples refusés");
Reject(() => ManagedCss.Build(existing, new PluginConfiguration { Enabled=true, Accent="url(https://attacker.invalid)" }), "couleur invalidée");
Reject(() => ManagedCss.Build(existing, new PluginConfiguration { Enabled=true, PanelOpacity=0 }), "opacité invalidée");
Reject(() => ManagedCss.Build(existing, new PluginConfiguration { Enabled=true, Title="a\nb" }), "contrôle caractère invalidé");
var hostile = ManagedCss.Build("", new PluginConfiguration { Enabled=true, Title="\"; } body { background: url(https://x.invalid) } /*" });
Require(!hostile.Contains("https://x.invalid"), "tentative d’injection CSS neutralisée");
var minimal = ManagedCss.Build("", new PluginConfiguration { Enabled=true, ShowLogo=false, ShowBackground=false });
Require(!minimal.Contains("var(--customlogo-image"), "désactivation du logo");
Require(minimal.Contains("background-color: #10101b !important"), "fond de secours opaque si désactivé");
var noTitle = ManagedCss.Build("", new PluginConfiguration {Enabled=true, ShowTitle=false});
Require(noTitle.Contains("::after {\n    content: none;"), "titre masquable indépendamment du logo");
var light = ManagedCss.Build("", new PluginConfiguration { Enabled=true, Accent="#FFFFFF" });
Require(light.Contains("--sb-button-text: #000000"), "contraste bouton clair");
var custom = new PluginConfiguration {Enabled=true, LogoHeight=150, BackgroundBrightness=65, BackgroundBlur=12, PanelAlignment="right", PanelWidth=580, PanelRadius=8, WelcomeText="Bienvenue au Sanctuaire", EntranceAnimation=true};
string customCss = ManagedCss.Build("", custom);
Require(customCss.Contains("height: 150px") && customCss.Contains("--sb-panel-width: 580px") && customCss.Contains("--sb-panel-radius: 8px"), "dimensions personnalisées");
Require(customCss.Contains("margin: auto max(1rem, 5vw) auto auto"), "formulaire à droite");
Require(customCss.Contains("backdrop-filter: blur(12px) brightness(65%)"), "filtre du fond uniquement");
Require(customCss.Contains("h1.sectionTitle::after,") && customCss.Contains(".visualLoginForm > h1::after"), "texte personnalisé sur les deux vues natives");
Require(customCss.Contains("animation: sb-login-appear 360ms ease-out both") && customCss.Contains("prefers-reduced-motion"), "animation facultative et réduction des animations");
Require(applied.Contains("backdrop-filter: none") && applied.Contains("animation: none") && !applied.Contains("h1.sectionTitle::after"), "nouveaux réglages neutres par défaut");
var noWelcome = ManagedCss.Build("", new PluginConfiguration {Enabled=true, ShowWelcome=false, WelcomeText="Ne pas afficher", ShowBackground=false, BackgroundBlur=20, BackgroundBrightness=30, PanelAlignment="left"});
Require(noWelcome.Contains("font-size: 0 !important; line-height: 0; margin: 0 !important;") && !noWelcome.Contains("h1.sectionTitle::after"), "message de bienvenue masquable");
Require(noWelcome.Contains("backdrop-filter: none"), "effets inactifs si fond masqué");
Require(noWelcome.Contains("margin: auto auto auto max(1rem, 5vw)"), "formulaire à gauche");
Reject(() => ManagedCss.Build("", new PluginConfiguration {Enabled=true, LogoHeight=181}), "taille logo hors limite");
Reject(() => ManagedCss.Build("", new PluginConfiguration {Enabled=true, BackgroundBrightness=29}), "luminosité hors limite");
Reject(() => ManagedCss.Build("", new PluginConfiguration {Enabled=true, BackgroundBlur=21}), "flou hors limite");
Reject(() => ManagedCss.Build("", new PluginConfiguration {Enabled=true, PanelWidth=621}), "largeur hors limite");
Reject(() => ManagedCss.Build("", new PluginConfiguration {Enabled=true, PanelRadius=-1}), "arrondi hors limite");
Reject(() => ManagedCss.Build("", new PluginConfiguration {Enabled=true, PanelAlignment="right; background:url(https://attacker.invalid)"}), "position arbitraire refusée");
Reject(() => ManagedCss.Build("", new PluginConfiguration {Enabled=true, WelcomeText=new string('a',121)}), "bienvenue trop longue refusée");
Reject(() => ManagedCss.Build("", new PluginConfiguration {Enabled=true, WelcomeText="a\nb"}), "bienvenue avec caractère de contrôle refusée");
var welcomeHostile = ManagedCss.Build("", new PluginConfiguration {Enabled=true, WelcomeText="\"; } body { background: url(https://x.invalid) } /*"});
Require(!welcomeHostile.Contains("https://x.invalid") && !welcomeHostile.Contains("body {"), "injection CSS via bienvenue neutralisée");
// Independent sources: last-used media stays in configuration but only selected media enters CSS.
const string tinyPng = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jR1sAAAAASUVORK5CYII=";
var sourceConfig = new PluginConfiguration {Enabled=true, LogoSource="upload", LogoUpload=tinyPng, BackgroundSource="none", BackgroundColor="#112233"};
var sourceCss = ManagedCss.Build("",sourceConfig);
Require(sourceCss.Contains(tinyPng) && sourceCss.Contains("background-color: #112233"), "logo importé et fond uni indépendants");
sourceConfig.LogoSource = "none";
Require(!ManagedCss.Build("",sourceConfig).Contains(tinyPng) && sourceConfig.LogoUpload == tinyPng, "source inactive non publiée, image conservée");
sourceConfig.BackgroundSource = "cached"; sourceConfig.BackgroundWebCopy = tinyPng;
Require(ManagedCss.Build("",sourceConfig).Contains(tinyPng), "copie Web locale");
sourceConfig.BackgroundSource = "direct"; sourceConfig.BackgroundDirectUrl = "https://example.com/image.png";
Require(!ManagedCss.Build("",sourceConfig).Contains(tinyPng), "URL directe ne divulgue pas la copie inactive");
Reject(()=>ManagedCss.Build("",new PluginConfiguration{Enabled=true,LogoSource="native"}), "source incompatible refusée");
Reject(()=>ManagedCss.Build("",new PluginConfiguration{Enabled=true,LogoUpload="data:image/svg+xml;base64,AAAA"}), "SVG importé refusé");
Reject(()=>ManagedCss.Build("",new PluginConfiguration{Enabled=true,LogoDirectUrl="http://example.com/image.png"}), "HTTP refusé");
Require(!ManagedCss.Build("",new PluginConfiguration{Enabled=true,LogoSource="upload"}).Contains("var(--customlogo-image"),"upload absent sans accès au plugin");
if (args.Length > 2) File.WriteAllText(args[2], customCss);
if (args.Length > 3) File.WriteAllText(args[3], noWelcome);
if (args.Length > 4) File.WriteAllText(args[4], standardActions);
if (args.Length != 0) File.WriteAllText(args[0], ManagedCss.Build("", active));
if (args.Length > 1) File.WriteAllText(args[1], ManagedCss.Build("", new PluginConfiguration {Enabled=true, ShowLogo=false, ShowBackground=false, ShowTitle=false}));
Console.WriteLine("Tous les tests ont réussi.");
