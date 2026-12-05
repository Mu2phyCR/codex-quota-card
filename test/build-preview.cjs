'use strict';
// Small static renderer for this project's trusted Markdown. No network or packages.
const fs=require('node:fs'),path=require('node:path');
const root=path.join(__dirname,'..'),docs=path.join(root,'docs');
const escape=s=>s.replace(/&/g,'&amp;').replace(/</g,'&lt;').replace(/>/g,'&gt;');
function render(file){
 const base=path.dirname(file),lines=fs.readFileSync(file,'utf8').replace(/^\uFEFF/,'').split(/\r?\n/);let out=[],code=false,table=false,list=false;
 function target(url){if(/^(https?:|#)/.test(url))return url;const [name,anchor]=url.split('#');const full=path.resolve(base,name);const pages={'README.md':'readme.en.html','README.zh-CN.md':'readme.zh-CN.html','docs/GETTING-STARTED.md':'guide.en.html','docs/GETTING-STARTED.zh-CN.md':'guide.zh-CN.html'};const key=path.relative(root,full).replace(/\\/g,'/');return (pages[key]||path.relative(docs,full).replace(/\\/g,'/'))+(anchor?'#'+anchor:'');}
 function inline(s){return escape(s).replace(/!\[([^\]]*)\]\(([^)]+)\)/g,(_,a,u)=>`<img alt="${a}" src="${target(u)}">`).replace(/\[([^\]]+)\]\(([^)]+)\)/g,(_,a,u)=>`<a href="${target(u)}">${a}</a>`).replace(/`([^`]+)`/g,'<code>$1</code>').replace(/\*\*([^*]+)\*\*/g,'<strong>$1</strong>');}
 for(let i=0;i<lines.length;i++){
  let s=lines[i];if(s.startsWith('```')){out.push(code?'</code></pre>':'<pre><code>');code=!code;continue}if(code){out.push(escape(s)+'\n');continue}
  if(!s.startsWith('|')&&table){out.push('</tbody></table>');table=false}if(!s.startsWith('- ')&&list){out.push('</ul>');list=false}
  if(!s.trim())continue;
  if(s.startsWith('|')){const cells=s.split('|').slice(1,-1).map(x=>x.trim());if(cells.every(x=>/^[-: ]+$/.test(x)))continue;let tag=table?'td':'th';if(!table){out.push('<table><tbody>');table=true}out.push('<tr>'+cells.map(x=>`<${tag}>${inline(x)}</${tag}>`).join('')+'</tr>');continue}
  const h=s.match(/^(#{1,6}) (.*)/);if(h){const id=h[2].toLowerCase().replace(/[^\p{L}\p{N} -]/gu,'').replace(/ /g,'-');out.push(`<h${h[1].length} id="${id}">${inline(h[2])}</h${h[1].length}>`);continue}
  if(s.startsWith('- ')){if(!list){out.push('<ul>');list=true}out.push('<li>'+inline(s.slice(2))+'</li>');continue}
  out.push('<p>'+inline(s)+'</p>');
 }
 if(list)out.push('</ul>');if(table)out.push('</tbody></table>');
 return '<!doctype html><html><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Murphy · Codex Quota Card</title><style>body{font:16px/1.8 Segoe UI,Microsoft YaHei UI,sans-serif;background:#0c1420;color:#dceaf7;max-width:900px;margin:40px auto;padding:0 24px}a{color:#8fd4ff}h1,h2{line-height:1.3;margin-top:40px}img{max-width:100%;max-height:540px;display:block;margin:24px 0;border-radius:12px}pre{background:#182a3c;padding:20px;overflow:auto;border-radius:12px}code{font-family:Consolas,monospace}table{border-collapse:collapse;width:100%}td,th{border-bottom:1px solid #32495d;padding:12px;text-align:left}li{margin:8px 0}</style></head><body><a href="preview.html">← 界面预览 / Gallery</a>'+out.join('\n')+'</body></html>';
}
for(const [input,output] of [['README.md','readme.en.html'],['README.zh-CN.md','readme.zh-CN.html'],['docs/GETTING-STARTED.md','guide.en.html'],['docs/GETTING-STARTED.zh-CN.md','guide.zh-CN.html']])fs.writeFileSync(path.join(docs,output),render(path.join(root,input)));
console.log('Built four static reading pages.');
