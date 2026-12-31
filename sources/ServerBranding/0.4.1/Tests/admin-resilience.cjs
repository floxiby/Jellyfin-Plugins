const fs=require('node:fs');
const {chromium}=require('playwright');
const assert=require('node:assert/strict');
(async()=>{
    const browser=await chromium.launch({executablePath:process.env.CHROMIUM||'/usr/bin/chromium',args:['--no-sandbox']});
    const fixture=fs.readFileSync(process.argv[2],'utf8');
    const config='({Enabled:true,Title:"Réglages récupérés"})';
    const common='window.saved=[]; window.ApiClient={getPluginConfiguration:async()=>'+config+',getJSON:()=>new Promise(()=>{}),getUrl:x=>x,updatePluginConfiguration:async(id,c)=>window.saved.push(c)};';
    try {
        const page=await browser.newPage();
        const errors=[];page.on('pageerror',e=>errors.push(e.message));
        // A missing CSS diagnostic response must not block editing; an unsupported
        // iframe setter must not stop loading, nor interfere with persistent settings.
        await page.setContent('<script>'+common+'Object.defineProperty(HTMLIFrameElement.prototype,"srcdoc",{set(){throw new DOMException("Bloqué","SecurityError")},configurable:true});</script>'+fixture);
        await page.waitForFunction(()=>!document.querySelector('#sbSettings').disabled,{},{timeout:2500});
        await page.waitForFunction(()=>!document.querySelector('#sbRetryPreview').hidden);
        assert.equal(await page.locator('#sbTitle').inputValue(),'Réglages récupérés');
        await page.locator('#sbTitle').fill('Sauvegarde sans aperçu');
        await page.locator('#sbForm button[type=submit]').click();
        await page.waitForFunction(()=>window.saved.length===1 && !document.querySelector('#sbSettings').disabled);
        assert.equal(await page.evaluate(()=>window.saved[0].Title),'Sauvegarde sans aperçu');
        // A delayed diagnostic must not overwrite save success.
        await page.waitForTimeout(6200);
        assert((await page.locator('#sbState').textContent()).includes('enregistrée'));
        await page.close();
        const retry=await browser.newPage();
        retry.on('pageerror',e=>errors.push(e.message));
        await retry.setContent('<script>'+common+'let calls=0;ApiClient.getPluginConfiguration=()=>++calls===1?new Promise(()=>{}):Promise.resolve('+config+');</script>'+fixture);
        await retry.waitForFunction(()=>!document.querySelector('#sbRetry').hidden,{},{timeout:15000});
        assert(await retry.locator('#sbSettings').evaluate(e=>e.disabled));
        assert(await retry.locator('#sbTitle').isDisabled());
        await retry.locator('#sbRetry').click();
        await retry.waitForFunction(()=>!document.querySelector('#sbSettings').disabled,{},{timeout:2500});
        assert.equal(await retry.locator('#sbTitle').inputValue(),'Réglages récupérés');
        await retry.waitForFunction(()=>document.querySelector('#sbPreviewFrame').contentDocument?.getElementById('sbLiveCss')?.textContent.includes('--sb-accent'));
        assert.deepEqual(errors,[]);
        console.log('OK : diagnostic bloqué, aperçu refusé, sauvegarde indépendante, délai de chargement et relance.');
    } finally {await browser.close();}
})().catch(err=>{console.error(err);process.exit(1)});
