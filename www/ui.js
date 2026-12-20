"use strict";
const $=id=>document.getElementById(id);
const icon=(path)=>'<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-linecap="round" stroke-linejoin="round" stroke-width="1.8"><path d="'+path+'"/></svg>';
const cameraIcon=icon('M3 6h11v12H3ZM14 10l7-4v12l-7-4Z');
const openIcon=icon('M2 19V5h8l2 3h8v3M2 19l3-8h17l-3 8Z');
const saveIcon=icon('M12 3v12m-5-5 5 5 5-5M4 16v5h16v-5');
const lab=Number(document.body.dataset.lab);
const faces=lab===1, search=lab===2, textLab=lab===3;
const title=['','Поиск лиц и глаз','Поиск объекта по образцу','Распознавание текста'][lab];
const method=['','Каскады Хаара','SIFT + RANSAC','Контурный анализ + Tesseract'][lab];
const examples=faces?['Портрет','Групповое фото','Без лиц']:search?['Коробка на столе','Карточка в повороте','Объекта нет']:['Русский','English','Цифры','Этикетка'];
const range=(id,name,v,min,max,step=1)=>'<label>'+name+'<output id="'+id+'Out">'+v+'</output><input id="'+id+'" type="range" value="'+v+'" min="'+min+'" max="'+max+'" step="'+step+'"></label>';
const check=(id,name,on=true)=>'<label><input type="checkbox" id="'+id+'" '+(on?'checked':'')+'>'+name+'</label>';
const key=(color,name)=>'<span><i class="key" style="background:'+color+'"></i>'+name+'</span>';
const save='<button id="save">'+saveIcon+'Сохранить PNG</button>';
const settings=faces?range('size','Мин. размер, пикс.',48,24,160,4)+range('neighbors','Соседей',5,2,12)+check('equalize','Выровнять гистограмму'):
search?range('ratio','Порог Лоу, %',75,45,95)+range('min','Мин. число инлаеров',10,6,60)+check('lines','Линии соответствий'):
'<select id="lang" aria-label="Язык"><option value="rus">Русский и цифры</option><option value="eng">Английский и цифры</option><option value="num">Только цифры</option></select><select id="mode" aria-label="Бинаризация"><option value="otsu">Порог Оцу</option><option value="adaptive">Адаптивный порог</option></select>'+range('min','Мин. высота, пикс.',15,4,90)+check('invert','Светлый текст',false)+'<select id="layer" aria-label="Слой"><option value="box">Рамки символов</option><option value="contour">Контуры и точки</option><option value="gray">Оттенки серого</option><option value="raw">Бинарная маска</option><option value="binary">После открытия</option><option value="pair">Оригинал и текст</option><option value="original">Оригинал</option></select>';
document.title='ЛР '+lab+' • '+title;
document.body.className='lab'+lab;
document.body.innerHTML=`
<header><div><svg class="logo" viewBox="0 0 30 30" stroke="currentColor" stroke-width="2.4" fill="none"><path d="M2 10V3h7m12 0h7v7m0 10v7h-7M9 27H2v-7"/><circle cx="15" cy="15" r="6"/></svg>
<b>Компьютерное зрение</b><span class="number">ЛР 0${lab}</span><span class="who">Олеников Валерий &nbsp; / &nbsp; ИДБ-23-17</span></div></header>
<main><div class="top"><h1>${title}</h1><nav>
${search?'<button id="pickRef">'+openIcon+'Образец</button>':''}
<button class="main" id="pick">${openIcon}${search?'Сцена':'Открыть файл'}</button>
${textLab?'<button id="txt">Сохранить TXT</button>':'<button id="start">'+cameraIcon+'Камера</button>'}${save}
</nav></div>
<div class="grid">
<article><div class="title"><span id="file">Загрузка примера</span><span id="status">Обработка</span></div>
<div class="stage"><canvas id="view"></canvas></div><div class="legend" id="legend"></div>
${textLab?'<div id="texts"><div><h3>Контурные шаблоны</h3><pre id="pattern"></pre></div><div><h3>Tesseract OCR</h3><pre id="ocrText"></pre></div></div>':''}
<div id="results" class="results"></div>
</article>
<aside><h2>Параметры</h2>${settings}
${textLab?'':'<select id="source" aria-label="Способ захвата"><option value="browser">Камера браузера</option><option value="native">Emgu CV · камера 0</option></select>'}
<hr><h2>Примеры</h2><div id="demos">${examples.map((e,i)=>'<button id="d'+i+'"><span>0'+(i+1)+'</span>'+e+'</button>').join('')}</div>
</aside></div>
<footer><span id="message" role="status">Подготовка примера…</span><strong>${method}</strong></footer></main>
<input type="file" accept="image/*" hidden id="input"><input type="file" accept="image/*" hidden id="refInput"><video muted playsinline hidden id="video"></video>`;
const view=$('view'),ctx=view.getContext('2d');
let src,ref,info,binary,grayImage,rawImage,stream=null,mode='',version=0,frameNo=0,sourceName='',refName='',templateKey='',worker=null,workerLang='';
function status(s,c=''){$('status').textContent=s;$('status').className=c}
function message(m,bad=false){$('message').textContent=m;$('message').className=bad?'bad':''}
function metrics(items){$('results').innerHTML=items.map(([a,b])=>'<div><b>'+a+'</b>'+b+'</div>').join('')}
function error(e){console.error(e);status('Ошибка','error');message(e.message||String(e),true)}
function download(url,name){let a=document.createElement('a');a.href=url;a.download=name;a.click()}
function canvas(w,h){const c=document.createElement('canvas');c.width=w;c.height=h;return c}
function copy(img,limit){
 let w=img.videoWidth||img.naturalWidth||img.width,h=img.videoHeight||img.naturalHeight||img.height;
 if(!w||!h)throw Error('Нет изображения.');
 const scale=Math.min(1,limit/Math.max(w,h)),c=canvas(Math.round(w*scale),Math.round(h*scale)),g=c.getContext('2d');
 g.fillStyle='white';g.fillRect(0,0,c.width,c.height);g.drawImage(img,0,0,c.width,c.height);return c;
}
async function imageFrom(file,limit=1600){
 let img=new Image(),url=typeof file==='string'?file:URL.createObjectURL(file);
 try{img.src=url;await img.decode();return copy(img,limit)}
 catch{throw Error('Не удалось открыть изображение. Попробуйте PNG или JPEG.')}
 finally{if(typeof file!=='string')URL.revokeObjectURL(url)}
}
async function api(action,c,params={}){
 let blob=c?await new Promise(resolve=>c.toBlob(resolve,'image/png')):null;
 let r=await fetch('/api/'+action+'?'+new URLSearchParams(params),{method:'POST',headers:{'X-SII':'1'},body:blob});
 if(!r.ok)throw Error((await r.json().catch(()=>({}))).error||'Ошибка обработки файла.');
 return r.json();
}
function setFrame(w,h){view.width=w;view.height=h}
function drawFace(){
 const w=src.width,h=src.height;setFrame(w*2+12,h);
 ctx.fillStyle='#e8edf4';ctx.fillRect(0,0,view.width,h);
 ctx.drawImage(src,0,0);ctx.translate(w+12,0);ctx.drawImage(src,0,0);
 const sw=Math.max(2.6,w/210);
 for(let [list,col] of [[info.faces,'#16f9ab'],[info.eyes,'#ffcd2b']]){
   for(let [x,y,b,t] of list){
     ctx.lineWidth=sw+1.6;ctx.strokeStyle='#131f3caa';ctx.strokeRect(x,y,b,t);
     ctx.lineWidth=sw;ctx.strokeStyle=col;ctx.strokeRect(x,y,b,t);
   }
 }
 $('legend').innerHTML='<span>Слева — исходный кадр</span>'+key('#12ba82','Лицо')+key('#eba907','Глаза');
 metrics([[info.faces.length,'Найдено лиц'],[info.eyes.length,'Найдено глаз'],[w+' × '+h,'Размер кадра'],[frameNo,'Кадр']]);
 status(info.faces.length>1?'Лица найдены':info.faces.length?'Лицо найдено':'Лиц нет',info.faces.length?'':'warn');
}
function drawSearch(){
 const h=Math.max(490,src.height),s=h/src.height,r=Math.min(h/ref.height,(h*.76)/ref.width);
 const x=Math.round(ref.width*r)+16,y=Math.round((h-ref.height*r)/2);
 setFrame(x+Math.round(src.width*s),h);
 ctx.fillStyle='#e8edf4';ctx.fillRect(0,0,view.width,h);
 ctx.drawImage(ref,0,y,x-16,h-y*2);ctx.drawImage(src,x,0,view.width-x,h);
 if($('lines').checked)info.lines.forEach(([a,b,c,d],i)=>{
   ctx.strokeStyle=['#00edc6cf','#ffc030d9','#70bbffdf'][i%3];ctx.lineWidth=Math.max(1.5,h/290);
   ctx.beginPath();ctx.moveTo(a*r,y+b*r);ctx.lineTo(x+c*s,d*s);ctx.stroke();
   for(let [u,v] of [[a*r,y+b*r],[x+c*s,d*s]]){ctx.fillStyle=ctx.strokeStyle;ctx.beginPath();ctx.arc(u,v,h/160,0,2*Math.PI);ctx.fill()}
 });
 if(info.outline.length){
   ctx.beginPath();info.outline.forEach(([u,v],i)=>ctx[i?'lineTo':'moveTo'](x+u*s,v*s));ctx.closePath();
   ctx.strokeStyle='#0e2c42';ctx.lineWidth=h/72;ctx.stroke();ctx.strokeStyle='#34ffc4';ctx.lineWidth=h/105;ctx.stroke();
 }
 metrics([[info.reference,'Точки образца'],[info.scene,'Точки сцены'],[info.good,'Пары после отбора'],[info.inliers,'Инлаеры']]);
 $('legend').innerHTML='<span>Слева — образец</span>'+key('#0abd90','Граница объекта')+($('lines').checked?'<span>Линии — '+info.lines.length+' пар</span>':'');
 status(info.outline.length?'Объект найден':'Объект не найден',info.outline.length?'':'warn');
}
function composeText(){
 const lines=$('ocrText').textContent.split(String.fromCharCode(10));
 const w=Math.max(src.width,520),h=Math.max(src.height,280);
 setFrame(w*2+8,h);
 ctx.fillStyle='white';ctx.fillRect(0,0,view.width,h);ctx.drawImage(src,(w-src.width)/2,(h-src.height)/2);
 ctx.fillStyle='#d4ddeb';ctx.fillRect(w,0,8,h);
 ctx.fillStyle='#162840';ctx.textAlign='center';ctx.textBaseline='middle';
 const step=Math.min(h/(lines.length+1),w/9);
 ctx.font='bold '+Math.max(1,step*.62)+'px Arial';
 lines.forEach((s,i)=>ctx.fillText(s,w*1.5+8,h/2+(i-(lines.length-1)/2)*step,w*.92));
}
function drawText(){
 let layer=$('layer').value,w=src.width,h=src.height;
 const image=({binary,gray:grayImage,raw:rawImage})[layer]||src;
 setFrame(w,h);ctx.drawImage(image,0,0);
 if(layer==='pair')composeText();
 if(['box','contour'].includes(layer))for(const b of info.boxes){
   let [x,y,r,t]=b.rect;ctx.lineWidth=Math.max(1.4,w/570);
   if(layer==='box'){
     ctx.strokeStyle=b.score<.75?'#d0680d':'#007dc9';ctx.strokeRect(x-2,y-2,r+4,t+4);
   }else{
     ctx.strokeStyle='#00b786';ctx.beginPath();b.points.forEach(([x,y],n)=>ctx[n?'lineTo':'moveTo'](x,y));ctx.closePath();ctx.stroke();
     ctx.fillStyle='#3450cf';for(let [x,y] of b.points)ctx.fillRect(x-1.5,y-1.5,3,3);
   }
 }
 $('legend').innerHTML=layer==='box'?key('#007dc9','Сходство ≥ 0,75')+key('#d0680d','Сходство < 0,75'):layer==='contour'?key('#00b786','Внешний контур')+key('#3450cf','64 точки'):$('layer').selectedOptions[0].text;
 metrics([[info.total,'Всего контуров'],[info.count,'Группы символов'],[info.count?(info.mean*100).toFixed(1).replace('.',',')+' %':'—','Сходство шаблонов'],[info.maxError<1e-10?'≈ 0':info.maxError.toExponential(1),'Макс. |Σ EV|']]);
}
function atlas(abc){
 const c=canvas(800,90*Math.ceil(abc.length/10)),g=c.getContext('2d');g.fillStyle='white';g.fillRect(0,0,c.width,c.height);
 g.font='bold 56px Arial';g.textAlign='center';g.fillStyle='black';
 [...abc].forEach((a,i)=>g.fillText(a,40+80*(i%10),67+90*Math.floor(i/10)));
 return c;
}
async function recognize(v){
 let l=$('lang').value,lang=l==='num'?'eng':l;
 const abc=(l==='rus'?'АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯ':l==='eng'?'ABCDEFGHIJKLMNOPQRSTUVWXYZ':'')+'0123456789';
 if(templateKey!==abc){await api('templates',atlas(abc),{abc});templateKey=abc}
 const result=await api('frame',src,{min:$('min').value,mode:$('mode').value,invert:+$('invert').checked});
 if(v!==version)return;
 info=result;[binary,grayImage,rawImage]=await Promise.all([info.binary,info.grayscale,info.raw].map(x=>imageFrom('data:image/png;base64,'+x,2200)));
 $('pattern').textContent=info.text||'Нет символов';$('ocrText').textContent='Чтение…';drawText();
 const base=location.origin+'/ocr';
 if(workerLang!==lang||!worker){
   if(worker)await worker.terminate();
   worker=null;
   worker=await Tesseract.createWorker(lang,1,{workerPath:base+'/worker.min.js',corePath:base+'/tesseract-core-lstm.wasm.js',
       langPath:base,gzip:false,cacheMethod:'none',workerBlobURL:false});
   workerLang=lang;
 }
 if(v!==version)return;
 await worker.setParameters({tessedit_pageseg_mode:'6',tessedit_char_whitelist:l==='num'?'0123456789 ':''});
 const data=(await worker.recognize($('mode').value==='adaptive'||$('invert').checked?binary:src)).data;
 if(v!==version)return;
 $('ocrText').textContent=data.text.trim()||'Нет текста';
 console.log('Tesseract OCR',data.text.trim());
 await fetch('/api/log',{method:'POST',headers:{'X-SII':'1'},body:data.text.trim()});
 drawText();status('Обработка завершена');message(info.limit?'Показаны первые 800 контуров. Выберите меньшую область.':'Шаблоны — прописные буквы и цифры. OCR читает также строчные буквы.');
}
async function analyze(v=version){
 if(!src||v!==version)return;
 const picture=src;
 if(!mode){status('Обработка…');message('Выполняется обработка изображения…')}
 if(textLab){await recognize(v);return}
 let q=faces?{size:$('size').value,neighbors:$('neighbors').value,equalize:+$('equalize').checked}:{min:$('min').value,ratio:$('ratio').value};
 const result=await api('frame',picture,q);
 if(v!==version)return;
 info=result;frameNo++;if(faces)drawFace();else drawSearch();
 message(mode?'Камера включена. Обработано кадров — '+frameNo+'. Нажмите «Стоп», чтобы зафиксировать результат.':
   faces?'Поиск глаз выполняется внутри верхней части каждой рамки лица.':'Образец — '+refName+'. Порог RANSAC — 3 пикселя.');
}
function stop(){
 const was=mode;mode='';version++;
 if(stream){stream.getTracks().forEach(t=>t.stop());stream=null;$('video').srcObject=null}
 if(was==='native')fetch('/api/stop',{method:'POST',headers:{'X-SII':'1'},keepalive:true}).catch(()=>{});
 if($('start')){$('start').innerHTML=cameraIcon+'Камера';$('start').classList.remove('live');$('source').disabled=false}
 if(was)message('Захват остановлен. На экране остался последний обработанный кадр.');
}
async function live(){
 if(mode){stop();return}
 stop();mode=$('source').value;let v=version;
 $('start').textContent='Стоп';$('start').classList.add('live');$('source').disabled=true;
 status('Запуск камеры');message('Ожидание видеопотока…');selectDemo(-1);frameNo=0;
 try{
   const video=$('video');
   if(mode==='browser'){
      const input=await navigator.mediaDevices.getUserMedia({video:{width:{ideal:800},height:{ideal:600}},audio:false});
      if(v!==version){input.getTracks().forEach(t=>t.stop());return}
      stream=input;video.srcObject=input;await video.play();
   }
   if(v!==version)return;
   sourceName=mode==='browser'?'Камера браузера':'Emgu CV · камера 0';$('file').textContent=sourceName;
   while(mode&&v===version){
      if(stream&&stream.getVideoTracks()[0].readyState==='ended')throw Error('Поток остановлен');
      const image=mode==='native'?await imageFrom('data:image/jpeg;base64,'+(await api('capture')).image):copy(video,800);
      if(v!==version)return;src=image;await analyze(v);await new Promise(r=>setTimeout(r,35));
   }
 }catch(e){if(v===version){stop();error(Error('Камера недоступна. Проверьте разрешение, закройте другие приложения или смените способ захвата. '+e.message))}}
}
function selectDemo(i){examples.forEach((_,j)=>$('d'+j).classList.toggle('chosen',i===j))}
async function setRef(f,name){
 const next=await imageFrom(f,980);
 await api('reference',next);
 ref=next;refName=name;
}
async function demo(i){
 stop();let v=version;selectDemo(i);
 const a=faces?['astronaut.png','team.jpg','iss.jpg']:search?['box_in_scene.png','scene.png','iss.jpg']:['rus.png','eng.png','numbers.png','label.png'];
 if(search){let name=i===1?'card.png':'box.png';await setRef('/examples/'+name,name)}
 if(textLab){$('lang').value=['rus','eng','num','rus'][i];$('invert').checked=i===3;$('mode').value='otsu';$('layer').value='box'}
 if(v!==version)return;
 src=await imageFrom('/examples/'+a[i]);sourceName=a[i];
 $('file').textContent=sourceName;frameNo=0;await analyze(v);
}
let queue=Promise.resolve();
function enqueue(fn){queue=queue.then(fn).catch(error);return queue}
function wire(id,reference=false){
 const el=$(id);
 el.onchange=()=>{const f=el.files[0];if(!f)return;el.value='';stop();selectDemo(-1);
   enqueue(async()=>{
     if(reference)await setRef(f,f.name);
     else{src=await imageFrom(f,textLab?2100:1600);
       if(textLab){
         $('mode').value='otsu';$('layer').value='box';
         const thumb=copy(src,96),data=thumb.getContext('2d').getImageData(0,0,thumb.width,thumb.height).data;
         let sum=0;
         for(let i=0;i<data.length;i+=4)sum+=data[i]*.299+data[i+1]*.587+data[i+2]*.114;
         $('invert').checked=sum<110*thumb.width*thumb.height;
       }
       sourceName=f.name;$('file').textContent=sourceName}
     frameNo=0;await analyze();
   })};
}
$('pick').onclick=()=>$('input').click();wire('input');
if(search){$('pickRef').onclick=()=>$('refInput').click();wire('refInput',true)}
if(!textLab){$('start').onclick=live;window.addEventListener('pagehide',stop)}
$('save').onclick=()=>download(view.toDataURL('image/png'),'Lab'+lab+'.png');
if(textLab)$('txt').onclick=()=>{
 let blob=new Blob(['\ufeffКонтурные шаблоны\n'+$('pattern').textContent+'\n\nTesseract OCR\n'+$('ocrText').textContent],{type:'text/plain;charset=utf-8'});
 let url=URL.createObjectURL(blob);download(url,'Lab3.txt');setTimeout(()=>URL.revokeObjectURL(url),2000)
};
examples.forEach((_,i)=>$('d'+i).onclick=()=>enqueue(()=>demo(i)));
document.querySelectorAll('aside input,aside select').forEach(el=>{
 if(el.type==='range')el.oninput=()=>$(el.id+'Out').value=el.value;
 el.onchange=()=>{
   if(el.id==='source'||mode)return;
   if(el.id==='layer'&&info)return drawText();
   if(el.id==='lines'&&info)return drawSearch();
   frameNo=0;enqueue(()=>analyze());
 }
});
enqueue(()=>demo(0));
