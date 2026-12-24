// Browser smoke test of the actual generated stylesheet, using a local DOM fixture
// with the Jellyfin 12.4 login structure. It does not authenticate or contact a server.
const fs = require('node:fs');
const { chromium } = require('playwright');
const assert = require('node:assert/strict');
const path = require('node:path');

(async function () {
    const css = fs.readFileSync(process.argv[2], 'utf8');
    const output = process.argv[3];
    const disabledCss = fs.readFileSync(process.argv[4], 'utf8');
    const customCss = fs.readFileSync(process.argv[5], 'utf8');
    const leftCss = fs.readFileSync(process.argv[6], 'utf8');
    const standardCss = process.argv[7] ? fs.readFileSync(process.argv[7], 'utf8') : null;
    const logo = 'url("data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jR1sAAAAASUVORK5CYII=")';
    // Synthetic wide banner only for testing fitting and dynamic CSS variable changes.
    const wideLogo = 'url("data:image/svg+xml;base64,' + Buffer.from('<svg xmlns="http://www.w3.org/2000/svg" width="500" height="100"><rect width="500" height="100" rx="10" fill="#805487"/><text x="250" y="64" font-family="sans-serif" font-size="40" fill="white" text-anchor="middle">CUSTOM LOGO</text></svg>').toString('base64')+'")';
    const browser = await chromium.launch({executablePath: process.env.CHROMIUM || '/usr/bin/chromium', args:['--no-sandbox']});
    const page = await browser.newPage({viewport:{width:1440,height:900}});
    const native = `
      <style>
      html,body{margin:0;height:100%;font-family:Arial,sans-serif;font-size:16px;background:#10101b}
      .backdropFixture{position:fixed;inset:0;background:repeating-linear-gradient(120deg,rgba(255,255,255,.17) 0 2px,transparent 2px 32px),linear-gradient(120deg,#596f87,#1c2546 60%,#362145);background-size:cover;background-position:center;}
      .hide{display:none!important}.standalonePage{padding-top:4.5em!important;padding-bottom:5em!important;}
      .page{position:absolute;inset:0}.margin-auto-y{margin-top:auto;margin-bottom:auto}
      .margin-auto-x{margin-left:auto;margin-right:auto}.sectionTitle{font-size:1.75rem}
      .inputLabel{display:inline-block;margin-bottom:.25em}.emby-input{display:block;width:100%;font:inherit;outline:none!important}
      .block{display:block;width:100%;box-sizing:border-box}.raised{padding:.65rem;cursor:pointer;font:inherit;}
      .flex{display:flex}.justify-content-center{justify-content:center}.align-items-center{align-items:center}
      .checkboxContainer{display:flex;position:relative;align-items:center;gap:8px;cursor:pointer}
      .emby-checkbox{accent-color:#5DC3AC;width:18px;height:18px}
      .itemsContainer{display:flex;flex-wrap:wrap}.card{background:#242536;color:#fff;border:1px solid #827a91;border-radius:8px;padding:12px}
      </style>`;
    const markup = `
      <div class="backdropFixture" aria-hidden="true"></div>
      <div id="loginPage" class="page standalonePage backdropPage">
        <div class="padded-left padded-right padded-bottom-page margin-auto-y">
          <form class="manualLoginForm margin-auto-x">
            <div class="padded-left padded-right flex align-items-center justify-content-center"><h1 class="sectionTitle">Veuillez vous connecter</h1></div>
            <div class="inputContainer"><label class="inputLabel" for="txtManualName">Identifiant</label><input class="emby-input" type="text" id="txtManualName" required autocomplete="username"></div>
            <div class="inputContainer"><label class="inputLabel" for="txtManualPassword">Mot de passe</label><input class="emby-input" type="password" id="txtManualPassword" autocomplete="current-password"></div>
            <label class="checkboxContainer"><input class="chkRememberLogin emby-checkbox" type="checkbox" checked><span>Rester connecté</span></label>
            <button type="submit" class="raised button-submit block">Se connecter</button>
            <div style="margin-top:.5em"><button type="button" class="raised cancel block btnCancel hide">Annuler</button></div>
          </form>
          <div class="visualLoginForm hide" style="text-align:center"><h1>Veuillez vous connecter</h1><div id="divUsers" class="itemsContainer vertical-wrap centered"><button class="card">Utilisateur</button></div></div>
          <div class="readOnlyContent" style="margin:.5em auto 1em">
            <button type="button" class="raised cancel block btnManual hide">Connexion manuelle</button>
            <button type="button" class="raised cancel block btnQuick">Connexion rapide</button>
            <button type="button" class="raised cancel block btnForgotPassword">Mot de passe oublié ?</button>
            <button type="button" class="raised block btnSelectServer hide">Changer de serveur</button>
            <div class="loginDisclaimerContainer"><div class="loginDisclaimer"></div></div>
          </div>
        </div>
      </div>`;
    await page.setContent('<!doctype html><html lang="fr"><head>'+native+'<style>'+css+'</style></head><body>'+markup+'</body></html>');
    const isVisible = s => page.locator(s).isVisible();
    const card = page.locator('#loginPage > .margin-auto-y');
    const before = () => card.evaluate(e => getComputedStyle(e,'::before').content);
    assert.equal(await before(), 'none');
    const heightWithout = (await card.boundingBox()).height;
    await page.evaluate(v=>document.documentElement.style.setProperty('--customlogo-image',v),logo);
    assert((await before()).includes('data:image/png'), 'Logo computed content: '+String(await before()).slice(0,200)+' / background '+await card.evaluate(e=>getComputedStyle(e,'::before').backgroundImage.slice(0,200)));
    const heightWith = (await card.boundingBox()).height;
    assert(heightWith > heightWithout + 80 && heightWith < heightWithout + 120, 'Logo reserves only its actual row');
    assert.equal(await page.locator('#loginPage').evaluate(e=>getComputedStyle(e).backgroundColor),'rgba(0, 0, 0, 0)');
    await page.evaluate(v=>document.documentElement.style.setProperty('--customlogo-image',v),wideLogo);
    assert((await before()).includes('data:image/svg+xml'));
    const fit = await card.evaluate(e=>getComputedStyle(e,'::before').backgroundSize);
    assert.equal(fit,'contain');
    await page.screenshot({path:output+'/wide-logo-test.png'});
    await page.evaluate(()=>document.documentElement.style.removeProperty('--customlogo-image'));
    assert.equal(await before(),'none');
    assert(Math.abs((await card.boundingBox()).height-heightWithout)<1,'No blank space without plugin');
    await page.evaluate(v=>document.documentElement.style.setProperty('--customlogo-image',v),logo);
    // Disabled sources override both fixtures without modifying them.
    const extra = await page.addStyleTag({content:disabledCss});
    assert.equal(await before(),'none');
    assert.equal(await card.evaluate(e=>getComputedStyle(e,'::after').content),'none');
    assert.equal(await page.locator('#loginPage').evaluate(e=>getComputedStyle(e).backgroundColor),'rgb(16, 16, 27)');
    await extra.evaluate(e=>e.remove());
    assert(await isVisible('#txtManualName'));
    assert(await isVisible('#txtManualPassword'));
    assert(await isVisible('.btnQuick'));
    assert(await isVisible('.btnForgotPassword'));
    assert(!(await isVisible('.btnManual')));
    assert(!(await isVisible('.btnCancel')));
    assert(!(await isVisible('.visualLoginForm')));
    assert(!(await isVisible('.btnSelectServer')));
    const quick = page.locator('.btnQuick');
    assert.equal(await quick.evaluate(e=>getComputedStyle(e).display), 'inline-flex');
    assert((await quick.boundingBox()).height >= 44, 'Touch target');
    if (standardCss) {
        await page.evaluate(s=>document.querySelector('head style:last-child').textContent=s,standardCss);
        assert.equal(await quick.evaluate(e=>getComputedStyle(e).display), 'block');
        await page.evaluate(s=>document.querySelector('head style:last-child').textContent=s,css);
    }
    await page.locator('#txtManualName').focus();
    await page.keyboard.press('Tab');
    assert(await page.locator('#txtManualPassword').evaluate(e=>e===document.activeElement));
    assert.equal(await page.locator('#txtManualPassword').evaluate(e=>getComputedStyle(e).outlineColor),'rgb(255, 255, 255)');
    await page.evaluate(()=>{
        const input=document.querySelector('#txtManualPassword');
        input.setAttribute('aria-invalid','true');
        const err=document.createElement('p');err.setAttribute('role','alert');err.textContent='Identifiants incorrects.';input.after(err);
        const dlg=document.createElement('div');dlg.className='dialog';dlg.setAttribute('role','alertdialog');dlg.innerHTML='<div class="dialogContent">Erreur de connexion</div><button>OK</button>';document.body.appendChild(dlg);
    });
    assert.equal(await page.locator('[role="alert"]').evaluate(e=>getComputedStyle(e).backgroundColor),'rgb(72, 35, 44)');
    assert.equal(await page.locator('[role="alertdialog"]').evaluate(e=>getComputedStyle(e).backgroundColor),'rgb(27, 25, 39)');
    await page.locator('#loginPage').evaluate(e=>e.classList.add('hide'));
    assert.notEqual(await page.locator('[role="alertdialog"]').evaluate(e=>getComputedStyle(e).backgroundColor),'rgb(27, 25, 39)');
    await page.locator('#loginPage').evaluate(e=>e.classList.remove('hide'));
    await page.evaluate(()=>{document.querySelector('[role="alert"]').remove();document.querySelector('[role="alertdialog"]').remove();document.querySelector('#txtManualPassword').removeAttribute('aria-invalid')});
    await page.screenshot({path:output+'/desktop-source-test.png'});
    await page.setViewportSize({width:390,height:844});
    const overflow = await page.locator('#loginPage').evaluate(e=>e.scrollWidth > e.clientWidth);
    assert(!overflow,'No horizontal overflow');
    assert(await isVisible('.button-submit'));
    const rect = await page.locator('.btnForgotPassword').boundingBox();
    assert(rect && rect.x >= 0 && rect.x+rect.width <= 390);
    await page.screenshot({path:output+'/mobile-source-test.png'});
    // Customized view: verify computed geometry and exact visible content in both modes.
    await page.setViewportSize({width:1440,height:900});
    const heading = page.locator('.manualLoginForm h1');
    assert.equal(await heading.evaluate(e=>getComputedStyle(e).fontSize),'15.2px');
    const styled = await page.addStyleTag({content:customCss});
    await page.waitForTimeout(410);
    const wide = await card.boundingBox();
    assert(Math.abs(wide.width-580)<1, 'Configured panel width');
    assert(Math.abs(wide.x+wide.width-(1440-72))<1, 'Right aligned');
    assert.equal(await card.evaluate(e=>getComputedStyle(e).borderRadius),'8px');
    assert.equal(await card.evaluate(e=>getComputedStyle(e,'::before').height),'150px');
    assert.equal(await card.evaluate(e=>getComputedStyle(e).animationName),'sb-login-appear');
    assert.equal(await heading.evaluate(e=>getComputedStyle(e).fontSize),'0px');
    assert.equal(await heading.evaluate(e=>getComputedStyle(e,'::after').content),'"Bienvenue au Sanctuaire"');
    assert.equal(await page.locator('#loginPage').evaluate(e=>getComputedStyle(e).backdropFilter),'blur(12px) brightness(0.65)');
    assert.equal(await page.locator('#txtManualName').evaluate(e=>getComputedStyle(e).filter),'none');
    await page.screenshot({path:output+'/right-custom-test.png'});
    await page.emulateMedia({reducedMotion:'reduce'});
    assert.equal(await card.evaluate(e=>getComputedStyle(e).animationName),'none');
    await page.setViewportSize({width:320,height:480});
    const small = await card.boundingBox();
    assert(Math.abs(small.x+small.width/2-160)<1, 'Centered on small screen');
    assert(!(await page.locator('#loginPage').evaluate(e=>e.scrollWidth > e.clientWidth)), 'No narrow screen overflow');
    await page.locator('#txtManualName').fill('utilisateur test');
    assert.equal(await page.locator('#txtManualName').inputValue(),'utilisateur test');
    await page.locator('.btnQuick').scrollIntoViewIfNeeded();
    assert((await page.locator('.btnQuick').boundingBox()).height>=44);
    await page.locator('.btnForgotPassword').scrollIntoViewIfNeeded();
    const forgot = await page.locator('.btnForgotPassword').boundingBox();
    assert(forgot.y >= 0 && forgot.y + forgot.height <= 480, 'Native button reachable by scrolling');
    await page.locator('#loginPage').evaluate(e=>e.scrollTop=0);
    await page.setViewportSize({width:390,height:844});
    await page.screenshot({path:output+'/mobile-custom-test.png'});
    // Native alternate view keeps its manual-login button available.
    await page.evaluate(() => {
        document.querySelector('.manualLoginForm').classList.add('hide');
        document.querySelector('.visualLoginForm').classList.remove('hide');
        document.querySelector('.btnManual').classList.remove('hide');
        document.querySelector('.btnQuick').classList.add('hide');
    });
    assert(!(await isVisible('#txtManualName')));
    assert(await isVisible('#divUsers'));
    assert(await isVisible('.btnManual'));
    assert(!(await isVisible('.btnQuick')));
    assert.equal(await page.locator('.visualLoginForm > h1').evaluate(e=>getComputedStyle(e,'::after').content),'"Bienvenue au Sanctuaire"');
    await styled.evaluate(e=>e.remove());
    await page.setViewportSize({width:1440,height:900});
    const left = await page.addStyleTag({content:leftCss});
    const leftBox = await card.boundingBox();
    assert(Math.abs(leftBox.x-72)<1, 'Left aligned');
    assert.equal(await page.locator('.visualLoginForm > h1').evaluate(e=>getComputedStyle(e).fontSize),'0px');
    assert.equal(await page.locator('.visualLoginForm > h1').evaluate(e=>getComputedStyle(e,'::after').content),'none');
    assert.equal(await page.locator('#loginPage').evaluate(e=>getComputedStyle(e).backdropFilter),'none');
    await page.screenshot({path:output+'/left-test.png'});
    await left.evaluate(e=>e.remove());
    // Ensure the page stays hidden when navigation hides it.
    await page.locator('#loginPage').evaluate(e=>e.classList.add('hide'));
    assert(!(await isVisible('#loginPage')));
    assert.equal(await page.locator('.backdropFixture').evaluate(e=>getComputedStyle(e).filter),'none');
    await browser.close();
    console.log('OK: sources dynamiques, logo présent/absent/large, désactivation du titre et des images, fond natif, taille/position/arrondi, luminosité/flou, bienvenue, animation, écran étroit, états natifs.');
})().catch(err=>{console.error(err);process.exit(1);});
