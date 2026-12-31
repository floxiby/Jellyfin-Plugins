const fs=require('node:fs');
const {chromium}=require('playwright');
const assert=require('node:assert/strict');
(async()=>{
    const browser=await chromium.launch({executablePath:process.env.CHROMIUM||'/usr/bin/chromium',args:['--no-sandbox']});
    const fixture=fs.readFileSync(process.argv[2],'utf8');
    const api='<script>window.ApiClient={getPluginConfiguration:async()=>({Enabled:true,Title:"Aperçu persistant"}),getJSON:async()=>({CustomCss:"/* Server Branding: BEGIN */ /* Server Branding: CSS v6 */ /* Server Branding: END */",SplashscreenEnabled:false}),getUrl:x=>x,updatePluginConfiguration:async()=>{}};</script>';
    const errors=[];
    async function check(width,height,nested) {
        const p=await browser.newPage({viewport:{width,height}});
        p.on('pageerror',e=>errors.push(e.message));
        const css='<style>body{margin:0;background:#191923;color:#eee;font:16px Arial;}.content-primary{padding:10px 20px;box-sizing:border-box}#scrollHost{height:calc(100vh - 64px);overflow-y:auto;overflow-x:hidden;margin-top:64px}input{font:inherit}</style>';
        await p.setContent(css+api+(nested?'<div id="scrollHost">'+fixture+'</div>':fixture));
        await p.waitForFunction(()=>!document.querySelector('#sbSettings').disabled&&document.querySelector('#sbPreviewFrame').contentDocument?.getElementById('sbLiveCss')?.textContent.includes('--sb-accent'));
        await p.waitForFunction(()=>document.querySelector('#sbPreviewScreen').offsetHeight>70);
        // Force additional content and go all the way down in the actual scroll root.
        await p.locator('#sbBackgroundSource').selectOption('direct');
        await p.evaluate(nested=>{const el=nested?document.getElementById('scrollHost'):document.scrollingElement;el.scrollTop=el.scrollHeight},nested);
        await p.waitForFunction(()=>{const screen=document.querySelector('#sbPreviewScreen').getBoundingClientRect();return screen.top>=0&&screen.bottom<=innerHeight+1&&screen.height>70;});
        const bottom=await p.evaluate(nested=>{const el=nested?document.getElementById('scrollHost'):document.scrollingElement;return el.scrollHeight-el.scrollTop-el.clientHeight},nested);
        assert(bottom<3, 'Should be at bottom of scroll root: '+bottom);
        // A setting changed at the bottom still updates the same iframe.
        await p.evaluate(()=>{window.originalPreview=document.querySelector('#sbPreviewFrame').contentDocument;const el=document.querySelector('#sbOpacity');el.value='80';el.dispatchEvent(new Event('input',{bubbles:true}));});
        await p.waitForFunction(()=>document.querySelector('#sbPreviewFrame').contentDocument===window.originalPreview&&window.originalPreview.getElementById('sbLiveCss').textContent.includes('--sb-panel-opacity: 0.80'));
        await p.locator('#sbPreviewToggle').click();
        assert(await p.locator('#sbPreviewBody').isHidden());
        await p.locator('#sbPreviewToggle').click();
        await p.waitForFunction(()=>{const r=document.querySelector('#sbPreviewScreen').getBoundingClientRect();return r.height>70&&r.top>=0&&r.bottom<=innerHeight+1});
        assert(await p.evaluate(()=>document.documentElement.scrollWidth<=document.documentElement.clientWidth));
        if(process.argv[3]) await p.screenshot({path:process.argv[3]+'/scroll-'+width+(nested?'-nested':'')+'.png'});
        await p.close();
    }
    try {
        await check(1440,900,false);
        await check(1000,720,true);
        await check(390,844,true);
        assert.deepEqual(errors,[]);
        console.log('OK : aperçu visible en bas de page, sur ordinateur et mobile, dans un défilement natif et imbriqué, rétractable et toujours actualisé.');
    } finally {await browser.close();}
})().catch(err=>{console.error(err);process.exit(1)});
