const fs=require('fs'), p=require('path'), os=require('os');
const {join}=p, {APPDATA:roam,LOCALAPPDATA:local,ProgramData}=process.env;
const read=f=>{try{return fs.readFileSync(f,'utf8').replace(/^\uFEFF/,'')}catch{return ''}};
const list=d=>{try{return fs.readdirSync(d)}catch{return []}};
const file=f=>{try{return fs.statSync(f).isFile()}catch{return false}};
const out=[],skip=new Set(['1812620','228980','3301060','431960']);
function add(Id,Name,Url,Icon,Exe,Marker=Exe){
 if(Name&&Name.trim()&&!/[\r\n]/.test(Name+Url))out.push({Id,Marker,Name:Name.trim(),Url,Icon:file(Icon)?Icon:'',Exe:file(Exe)?Exe:''});
}
function steam(root){
 const libraries=new Set([p.normalize(root).toLowerCase()]);
 for(const m of read(join(root,'steamapps','libraryfolders.vdf')).matchAll(/"path"\s+"([^"]+)"/gi))libraries.add(p.normalize(m[1]).toLowerCase());
 const icons=new Map();
 for(const dir of [join(roam,'Microsoft/Windows/Start Menu/Programs/Steam'),process.argv[3]]){
  for(const f of list(dir).filter(f=>/\.url$/i.test(f))){
   const text=read(join(dir,f)),id=text.match(/steam:\/\/rungameid\/(\d+)/i)?.[1],ico=text.match(/^IconFile=(.+)$/mi)?.[1]?.trim();
   if(id&&file(ico))icons.set(id,ico);
  }
 }
 for(const lib of libraries){
  const apps=join(lib,'steamapps');
  for(const f of list(apps).filter(f=>/^appmanifest_\d+\.acf$/i.test(f))){
   const text=read(join(apps,f)), get=k=>text.match(new RegExp('"'+k+'"\\s+"([^"]+)"','i'))?.[1];
   const id=get('appid'),dir=join(apps,'common',get('installdir')||'');
   if(!/^\d+$/.test(id)||skip.has(id)||!(Number(get('StateFlags'))&4)||!get('installdir')||!fs.existsSync(dir))continue;
   const hash=list(join(root,'appcache/librarycache',id)).find(n=>/^[a-f0-9]{40}\.jpg$/i.test(n));
   const exe=list(dir).filter(n=>/\.exe$/i.test(n)&&!/unins|crash|setup|redist|anti.cheat/i.test(n))[0];
   add('steam-'+id,get('name'),'steam://rungameid/'+id,icons.get(id)||join(root,'steam/games',p.parse(hash||'').name+'.ico'),exe?join(dir,exe):join(root,"steam.exe"),join(apps,f));
  }
 }
}
function epic(){
 function item(dir,exe,name,ns,item,app){
  if(!dir||!app||!exe||!file(join(dir,exe)))return;
  const key=[ns,item,app].filter(Boolean).map(encodeURIComponent).join('%3A');
  add('epic-'+app,name||p.basename(dir),'com.epicgames.launcher://apps/'+key+'?action=launch&silent=true','',join(dir,exe));
 }
 const old=join(ProgramData,'Epic/EpicGamesLauncher/Data/Manifests');
 for(const f of list(old).filter(f=>f.endsWith('.item')))try{
  const a=JSON.parse(read(join(old,f)));
  if(!a.bIsIncompleteInstall&&!a.bIsApplicationData)item(a.InstallLocation,a.LaunchExecutable,a.DisplayName,a.CatalogNamespace,a.CatalogItemId,a.AppName);
 }catch{}
 for(const line of read(join(local,'com.epicgames.eglv2/installations.jsonl')).split(/\r?\n/))try{
  const a=JSON.parse(line);if(a.complete)item(a.dir,a.launchExecutable,a.displayName,a.namespace,a.itemId,a.artifactId);
 }catch{}
}
async function hydra(){
 const base=join(roam,'hydralauncher-native'),src=join(base,'hydra-db');
 const files=list(src).filter(n=>/^(CURRENT|MANIFEST-\d+|\d+\.(ldb|log))$/.test(n));
 if(!files.includes('CURRENT'))return;
 const cache=join(__dirname,'hydra-cache.json');
 const signature=files.map(n=>{const st=fs.statSync(join(src,n));return n+':'+st.size+':'+st.mtimeMs}).join('|');
 let games;
 try{const data=JSON.parse(read(cache));if(data.signature===signature)games=data.games}catch{}
 if(!games){
  const {ClassicLevel}=require('classic-level');
  const tmp=fs.mkdtempSync(join(os.tmpdir(),'PainelGames-'));
  const db=new ClassicLevel(tmp,{createIfMissing:false});
  try{
   for(const f of files)fs.copyFileSync(join(src,f),join(tmp,f));
   await db.open();games=[];
   for await(const [key,v] of db.iterator({gte:'!games!',lt:'!games"'})){
    const a=JSON.parse(v);if(a.isDeleted||!a.executablePath)continue;
    const [,shop,id]=key.match(/^!games!([\w-]+):([\w-]+)$/)||[];
    if(shop&&id&&!skip.has(id))games.push({shop,id,name:a.title,exe:a.executablePath});
   }
   fs.writeFileSync(cache,JSON.stringify({signature,games}));
  }finally{await db.close();fs.rmSync(tmp,{recursive:true,force:true})}
 }
 for(const {shop,id,name,exe} of games)if(file(exe))
  add('hydra-'+shop+'-'+id,name,'hydralauncher://run?shop='+shop+'&objectId='+id,join(base,'Assets',shop+'-'+id,'icon.ico'),exe);
}
(async()=>{for(const scan of [()=>steam(process.argv[2]),epic,hydra])try{await scan()}catch(e){console.error(e.message)}
process.stdout.write(JSON.stringify(out))})();
