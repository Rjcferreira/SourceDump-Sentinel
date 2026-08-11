import { useEffect, useMemo, useRef, useState } from "react";
import {
  ArrowsClockwise, Bell, CheckCircle, DesktopTower, DownloadSimple, FileCsv,
  FloppyDisk, Funnel, Gear, Globe, HardDrives, Lock, MagnifyingGlass, Network,
  Plus, Prohibit, Pulse, ShieldCheck, ShieldWarning, Sliders, Timer, Trash,
  Warning, WifiHigh,
} from "@phosphor-icons/react";

export const pageTitles = {
  traffic:"Tráfego em tempo real", threats:"Ameaças", network:"Interfaces & Serviços",
  blacklist:"Bloqueios", rules:"Regras & Proteções", settings:"Configuração",
  reports:"Relatórios", history:"Histórico", alerts:"Alertas",
};

const descriptions = {
  traffic:"Telemetria real de todas as interfaces, atualizada a cada segundo.",
  threats:"Eventos classificados por risco, origem e evidência observada.",
  network:"Inventário automático dos adaptadores e serviços escutados neste host.",
  blacklist:"Regras temporárias da Firewall do Windows, com expiração e remoção manual.",
  rules:"Limiares adaptativos e salvaguardas contra bloqueios indevidos.",
  settings:"Configuração persistente do agente, painel e linha de base.",
  reports:"Resumo operacional e exportação auditável dos eventos de segurança.",
  history:"Linha temporal completa das decisões e ações executadas pelo Sentinel.",
  alerts:"Severidade, som e retenção dos avisos apresentados pelo painel.",
};

const demoEvents = [];

const demoConfig = {
  panelBindMode:"LocalOnly",panelPort:8090,learningMinutes:10,banMinutes:5,
  connectionsPerSecond:220,distinctPortsPerWindow:24,autoBlock:true,
  protectRemoteSession:true,enableConnectionSpikeProtection:true,
  enablePortScanProtection:true,enableAlerts:true,alertSound:false,
  alertMinimumLevel:"MEDIA",historyRetentionDays:7,allowList:[],
};

function useApi(path, fallback, interval=0){
  const [value,setValue]=useState(fallback); const [loading,setLoading]=useState(true); const [error,setError]=useState("");
  const load=async()=>{try{const r=await fetch(path,{cache:"no-store"});if(!r.ok)throw new Error(`${r.status}`);setValue(await r.json());setError("")}catch{setError("Dados indisponíveis")}finally{setLoading(false)}};
  useEffect(()=>{load();if(!interval)return;const id=setInterval(load,interval);return()=>clearInterval(id)},[path,interval]);
  return {value,setValue,loading,error,reload:load};
}

function Panel({title,tools,children,className=""}){return <section className={`op-panel ${className}`}><header><b>{title}</b>{tools}</header><div className="op-body">{children}</div></section>}
function PageHead({page,icon:Icon,children}){return <div className="op-head"><div className="op-head-icon"><Icon weight="duotone"/></div><div><span>CONTROLO OPERACIONAL</span><h2>{pageTitles[page]}</h2><p>{descriptions[page]}</p></div>{children&&<aside>{children}</aside>}</div>}
function Badge({children,tone="cyan"}){return <span className={`op-badge ${tone}`}>{children}</span>}
function Empty({children="Sem registos para apresentar."}){return <div className="op-empty"><CheckCircle/><span>{children}</span></div>}
function Toast({message}){return message?<div className="op-toast"><CheckCircle/> {message}</div>:null}
function Button({children,onClick,tone="",type="button",disabled=false}){return <button type={type} className={`op-button ${tone}`} onClick={onClick} disabled={disabled}>{children}</button>}

function LiveGraph({samples=[]}){
  const canvas=useRef(null);
  useEffect(()=>{const c=canvas.current,ctx=c?.getContext("2d");if(!ctx)return;const rect=c.getBoundingClientRect(),dpr=devicePixelRatio||1;c.width=rect.width*dpr;c.height=rect.height*dpr;ctx.scale(dpr,dpr);const w=rect.width,h=rect.height,p={l:52,r:14,t:15,b:25};ctx.clearRect(0,0,w,h);ctx.strokeStyle="#1b2a34";ctx.fillStyle="#7f909e";ctx.font="10px Segoe UI";for(let i=0;i<5;i++){const y=p.t+(h-p.t-p.b)*i/4;ctx.beginPath();ctx.moveTo(p.l,y);ctx.lineTo(w-p.r,y);ctx.stroke()}const rows=samples,pps=rows.at?.(-1)?.metricMode==="pps",rx=pps?"receivedPps":"receivedMbps",tx=pps?"sentPps":"sentMbps";const peak=Math.max(1,...rows.map(x=>Math.max(x[rx]||0,x[tx]||0,pps?0:(x.blockedMbps||0))))*1.15;const draw=(key,color)=>{if(rows.length<2)return;ctx.beginPath();rows.forEach((v,i)=>{const x=p.l+(w-p.l-p.r)*i/Math.max(1,rows.length-1);const y=p.t+(h-p.t-p.b)*(1-(v[key]||0)/peak);i?ctx.lineTo(x,y):ctx.moveTo(x,y)});ctx.strokeStyle=color;ctx.lineWidth=1.5;ctx.stroke()};draw(rx,"#16cef3");draw(tx,"#7e8c98");if(!pps)draw("blockedMbps","#f6ad12");ctx.fillText(`${peak.toFixed(1)} ${pps?"PPS":"Mbps"}`,3,p.t+4);ctx.fillText("0",35,h-p.b+3)},[samples]);
  return <canvas className="op-live-graph" ref={canvas}/>;
}

function TrafficPage({data}){
  const api=useApi("/api/telemetry",data.history||[],1000);const samples=api.value||[];const last=samples.at?.(-1)||{},pps=(last.metricMode||data.metricMode)==="pps",unit=pps?"PPS":"Mbps",rx=pps?(last.receivedPps??data.receivedPps??0):(last.receivedMbps??data.receivedMbps??0),tx=pps?(last.sentPps??data.sentPps??0):(last.sentMbps??data.sentMbps??0);
  return <><PageHead page="traffic" icon={Pulse}><Badge tone={api.error?"amber":"green"}>{api.error||`TELEMETRIA REAL · ${unit}`}</Badge></PageHead><div className="op-metrics"><Metric label="RECEBIDO" value={`${rx.toFixed(pps?1:2)} ${unit}`} note="todas as interfaces"/><Metric label="ENVIADO" value={`${tx.toFixed(pps?1:2)} ${unit}`} note="tráfego de saída"/><Metric label="REJEITADO" value={`${(last.blockedMbps??data.blockedMbps??0).toFixed(2)} Mbps`} note="regras Sentinel"/><Metric label="LIGAÇÕES" value={last.connections??data.activeConnections??0} note="estado atual"/></div><Panel title="OSCILAÇÃO DOS ÚLTIMOS 15 MINUTOS" tools={<div className="op-legend"><i className="cyan-dot"/>Recebido<i className="gray-dot"/>Enviado{!pps&&<><i className="amber-dot"/>Rejeitado</>}</div>}><LiveGraph samples={samples}/></Panel><Panel title="AMOSTRAS RECENTES"><div className="op-table-wrap"><table className="op-table"><thead><tr><th>HORA</th><th>RECEBIDO</th><th>ENVIADO</th><th>REJEITADO</th><th>LIGAÇÕES</th></tr></thead><tbody>{samples.slice(-12).reverse().map((x,i)=>{const rowPps=x.metricMode==="pps";return <tr key={i}><td>{new Date(x.at).toLocaleTimeString()}</td><td className="cyan">{(rowPps?x.receivedPps:x.receivedMbps)?.toFixed(rowPps?1:3)} {rowPps?"PPS":"Mbps"}</td><td>{(rowPps?x.sentPps:x.sentMbps)?.toFixed(rowPps?1:3)} {rowPps?"PPS":"Mbps"}</td><td className="amber">{x.blockedMbps?.toFixed(3)} Mbps</td><td>{x.connections}</td></tr>})}</tbody></table></div></Panel></>;
}

function Metric({label,value,note}){return <div className="op-metric"><span>{label}</span><b>{value}</b><small>{note}</small></div>}

function ThreatsPage(){
  const api=useApi("/api/events?limit=250",demoEvents,3000);const [filter,setFilter]=useState("TODAS");const [query,setQuery]=useState("");const rows=(api.value||[]).filter(x=>(filter==="TODAS"||x.level===filter)&&(x.title+x.source).toLowerCase().includes(query.toLowerCase()));
  return <><PageHead page="threats" icon={ShieldWarning}><Badge tone="red">{rows.filter(x=>x.level==="ALTA").length} PRIORIDADE ALTA</Badge></PageHead><div className="op-toolbar"><label className="op-search"><MagnifyingGlass/><input value={query} onChange={e=>setQuery(e.target.value)} placeholder="Pesquisar origem ou evento"/></label><label className="op-select"><Funnel/><select value={filter} onChange={e=>setFilter(e.target.value)}><option>TODAS</option><option>ALTA</option><option>MÉDIA</option><option>BAIXA</option></select></label><Button onClick={api.reload}><ArrowsClockwise/> Atualizar</Button></div><Panel title="EVENTOS DETETADOS"><EventTable rows={rows}/></Panel></>;
}
function EventTable({rows}){return rows.length?<div className="op-table-wrap"><table className="op-table"><thead><tr><th>DATA / HORA</th><th>NÍVEL</th><th>EVENTO</th><th>ORIGEM</th><th>EVIDÊNCIA</th></tr></thead><tbody>{rows.map((x,i)=><tr key={`${x.at}-${i}`}><td>{new Date(x.at).toLocaleString()}</td><td><Badge tone={x.level==="ALTA"?"red":x.level.includes("M")?"amber":"cyan"}>{x.level}</Badge></td><td><b>{x.title}</b></td><td>{x.source}</td><td>{x.value}</td></tr>)}</tbody></table></div>:<Empty/>}

const demoInterfaces=[];
const demoServices=[];
function NetworkPage(){
  const nets=useApi("/api/interfaces",demoInterfaces,5000),services=useApi("/api/services",demoServices,5000);
  return <><PageHead page="network" icon={Network}><Badge tone="green">{nets.value.filter(x=>x.status==="Up").length} ATIVAS</Badge></PageHead><div className="op-interface-grid">{nets.value.map(n=><Panel key={n.id} title={n.name} tools={<Badge tone={n.status==="Up"?"green":"amber"}>{n.status}</Badge>}><div className="op-interface"><WifiHigh/><div><b>{n.description}</b><span>{n.type} · {n.speedMbps} Mbps</span><small>{n.addresses.join(" · ")}</small></div></div><div className="op-io"><span>RECEBIDO <b>{n.receivedBytes?formatBytes(n.receivedBytes):`${(n.receivedPackets||0).toLocaleString()} pacotes`}</b></span><span>ENVIADO <b>{n.sentBytes?formatBytes(n.sentBytes):`${(n.sentPackets||0).toLocaleString()} pacotes`}</b></span></div></Panel>)}</div><ServicesPanel rows={services.value}/></>;
}
function ServicesPanel({rows}){const[query,setQuery]=useState("");const[limit,setLimit]=useState(20);const filtered=rows.filter(s=>`${s.protocol} ${s.address} ${s.port}`.toLowerCase().includes(query.toLowerCase()));const visible=filtered.slice(0,limit);return <Panel title={`SERVIÇOS ESCUTADOS (${rows.length})`} tools={<label className="op-mini-search"><MagnifyingGlass/><input value={query} onChange={e=>{setQuery(e.target.value);setLimit(20)}} placeholder="Filtrar porta"/></label>}><div className="op-table-wrap"><table className="op-table"><thead><tr><th>PROTOCOLO</th><th>ENDEREÇO DE ESCUTA</th><th>PORTA</th><th>EXPOSIÇÃO</th></tr></thead><tbody>{visible.map((s,i)=><tr key={`${s.protocol}-${s.address}-${s.port}-${i}`}><td><Badge>{s.protocol}</Badge></td><td>{s.address}</td><td><b>{s.port}</b></td><td><Badge tone={s.address==="127.0.0.1"||s.address==="::1"?"green":"amber"}>{s.address==="127.0.0.1"||s.address==="::1"?"LOCAL":"REDE"}</Badge></td></tr>)}</tbody></table></div>{visible.length<filtered.length&&<div className="op-more"><Button onClick={()=>setLimit(x=>x+20)}>Mostrar mais {Math.min(20,filtered.length-visible.length)}</Button></div>}</Panel>}
function formatBytes(v=0){if(v<1024)return `${v} B`;if(v<1048576)return `${(v/1024).toFixed(1)} KB`;if(v<1073741824)return `${(v/1048576).toFixed(1)} MB`;return `${(v/1073741824).toFixed(2)} GB`}

function BlocksPage(){
  const api=useApi("/api/blocks",[],3000);const [form,setForm]=useState({address:"",reason:"Bloqueio manual",minutes:5});const [message,setMessage]=useState("");
  const add=async e=>{e.preventDefault();setMessage("");try{const r=await fetch("/api/blocks",{method:"POST",headers:{"Content-Type":"application/json"},body:JSON.stringify({...form,minutes:+form.minutes})});const body=await r.json();if(!r.ok)throw new Error(body.error);setForm({...form,address:""});setMessage("Endereço bloqueado.");api.reload()}catch(e){setMessage(e.message||"Não foi possível bloquear.")}};
  const remove=async ip=>{await fetch(`/api/blocks/${encodeURIComponent(ip)}`,{method:"DELETE"});setMessage("Bloqueio removido.");api.reload()};
  return <><PageHead page="blacklist" icon={Prohibit}><Badge tone={api.value.length?"red":"green"}>{api.value.length} ATIVOS</Badge></PageHead><Panel title="NOVO BLOQUEIO MANUAL"><form className="op-form-row" onSubmit={add}><label>Endereço IP<input required value={form.address} onChange={e=>setForm({...form,address:e.target.value})} placeholder="203.0.113.10"/></label><label>Motivo<input value={form.reason} onChange={e=>setForm({...form,reason:e.target.value})}/></label><label>Minutos<input type="number" min="5" value={form.minutes} onChange={e=>setForm({...form,minutes:e.target.value})}/></label><Button type="submit" tone="danger"><Plus/> Bloquear</Button></form><Toast message={message}/></Panel><Panel title="REGRAS SENTINEL NA FIREWALL"><div className="op-table-wrap">{api.value.length?<table className="op-table"><thead><tr><th>ENDEREÇO</th><th>MOTIVO</th><th>CRIADO</th><th>EXPIRA</th><th>AÇÃO</th></tr></thead><tbody>{api.value.map(x=><tr key={x.address}><td><b>{x.address}</b></td><td>{x.reason}</td><td>{new Date(x.blockedAt).toLocaleString()}</td><td>{new Date(x.expiresAt).toLocaleString()}</td><td><Button onClick={()=>remove(x.address)}><Trash/> Remover</Button></td></tr>)}</tbody></table>:<Empty>Nenhum endereço bloqueado neste momento.</Empty>}</div></Panel></>;
}

function Toggle({label,description,checked,onChange}){return <label className="op-toggle-row"><span><b>{label}</b><small>{description}</small></span><input type="checkbox" checked={!!checked} onChange={e=>onChange(e.target.checked)}/><i/></label>}
function NumberField({label,value,onChange,min=0,max=100000,note}){return <label className="op-field"><span>{label}</span><input type="number" min={min} max={max} value={value} onChange={e=>onChange(+e.target.value)}/>{note&&<small>{note}</small>}</label>}
function useConfig(){const api=useApi("/api/config",demoConfig);const [draft,setDraft]=useState(demoConfig);const [message,setMessage]=useState("");useEffect(()=>setDraft(api.value),[api.value]);const save=async()=>{try{const r=await fetch("/api/config",{method:"PUT",headers:{"Content-Type":"application/json"},body:JSON.stringify(draft)});if(!r.ok)throw new Error();setDraft(await r.json());setMessage("Configuração guardada com sucesso.")}catch{setMessage("Pré-visualização: valores atualizados localmente.")}};return{draft,setDraft,message,save}}

function RulesPage(){const c=useConfig();return <><PageHead page="rules" icon={ShieldCheck}><Button tone="primary" onClick={c.save}><FloppyDisk/> Guardar regras</Button></PageHead><div className="op-two"><Panel title="MOTORES DE PROTEÇÃO"><Toggle label="Bloqueio automático" description="Aplica regras apenas em proteção ativa." checked={c.draft.autoBlock} onChange={v=>c.setDraft({...c.draft,autoBlock:v})}/><Toggle label="Picos de ligações" description="Deteta muitas ligações da mesma origem." checked={c.draft.enableConnectionSpikeProtection} onChange={v=>c.setDraft({...c.draft,enableConnectionSpikeProtection:v})}/><Toggle label="Varrimento de portas" description="Deteta uma origem a tocar vários serviços." checked={c.draft.enablePortScanProtection} onChange={v=>c.setDraft({...c.draft,enablePortScanProtection:v})}/><Toggle label="Proteger sessão remota" description="Coloca automaticamente o administrador RDP em segurança." checked={c.draft.protectRemoteSession} onChange={v=>c.setDraft({...c.draft,protectRemoteSession:v})}/></Panel><Panel title="LIMITES ADAPTATIVOS"><div className="op-fields"><NumberField label="Ligações por segundo" value={c.draft.connectionsPerSecond} min={20} onChange={v=>c.setDraft({...c.draft,connectionsPerSecond:v})}/><NumberField label="Portas distintas / janela" value={c.draft.distinctPortsPerWindow} min={5} onChange={v=>c.setDraft({...c.draft,distinctPortsPerWindow:v})}/><NumberField label="Duração do bloqueio" value={c.draft.banMinutes} min={5} note="mínimo 5 minutos" onChange={v=>c.setDraft({...c.draft,banMinutes:v})}/></div></Panel></div><Toast message={c.message}/><Panel title="SALVAGUARDAS NÃO NEGOCIÁVEIS"><div className="op-safety"><div><Lock/><span><b>Loopback e endereços do host</b><small>Nunca são candidatos a bloqueio.</small></span></div><div><DesktopTower/><span><b>Sessão RDP atual</b><small>Detetada mesmo quando usa uma porta personalizada.</small></span></div><div><Timer/><span><b>Expiração automática</b><small>Todas as regras Sentinel têm prazo.</small></span></div></div></Panel></>}

function SettingsPage(){const c=useConfig();const allow=(c.draft.allowList||[]).join("\n");return <><PageHead page="settings" icon={Gear}><Button tone="primary" onClick={c.save}><FloppyDisk/> Guardar configuração</Button></PageHead><div className="op-two"><Panel title="PAINEL LOCAL"><div className="op-fields"><label className="op-field"><span>Modo de acesso</span><select value={c.draft.panelBindMode} onChange={e=>c.setDraft({...c.draft,panelBindMode:e.target.value})}><option value="LocalOnly">Apenas este computador</option><option value="Lan">Rede local / privada</option></select><small>Alterar exige reiniciar o agente.</small></label><NumberField label="Porta do painel" value={c.draft.panelPort} min={1025} max={65535} onChange={v=>c.setDraft({...c.draft,panelPort:v})}/><NumberField label="Aprendizagem inicial" value={c.draft.learningMinutes} min={0} max={120} note="minutos antes da ativação" onChange={v=>c.setDraft({...c.draft,learningMinutes:v})}/></div></Panel><Panel title="LISTA SEGURA"><label className="op-field"><span>Um endereço IP por linha</span><textarea rows="8" value={allow} onChange={e=>c.setDraft({...c.draft,allowList:e.target.value.split(/\r?\n/).map(x=>x.trim()).filter(Boolean)})} placeholder="Endereços de administração autorizados"/><small>Além da deteção automática da sessão RDP.</small></label></Panel></div><Toast message={c.message}/><Panel title="LOCALIZAÇÃO DOS DADOS"><div className="op-paths"><div><HardDrives/><span>Configuração<b>%ProgramData%\SourceDumpSentinel\config.json</b></span></div><div><FileCsv/><span>Auditoria<b>%ProgramData%\SourceDumpSentinel\logs</b></span></div><div><Globe/><span>Painel<b>localhost:{c.draft.panelPort}</b></span></div></div></Panel></>}

const demoReport={totalEvents:0,highEvents:0,mediumEvents:0,activeSources:0,activeConnections:0,blockedHosts:0,exposedServices:0,averageReceivedMbps:0,peakReceivedMbps:0};
function ReportsPage(){const api=useApi("/api/reports/summary",demoReport,5000);const r=api.value;return <><PageHead page="reports" icon={FileCsv}><a className="op-button primary" href="/api/reports/export" download><DownloadSimple/> Exportar CSV</a></PageHead><div className="op-metrics"><Metric label="EVENTOS" value={r.totalEvents} note="período disponível"/><Metric label="ALTA PRIORIDADE" value={r.highEvents} note="exigem revisão"/><Metric label="PICO RECEBIDO" value={`${r.peakReceivedMbps} Mbps`} note="maior amostra"/><Metric label="ORIGENS" value={r.activeSources} note="observadas"/></div><div className="op-two"><Panel title="EFICÁCIA OPERACIONAL"><div className="op-report-score"><ShieldCheck/><strong>{r.blockedHosts||0}</strong><span>origens atualmente bloqueadas</span></div></Panel><Panel title="RESUMO DO HOST"><div className="op-summary"><div>Serviços expostos <b>{r.exposedServices}</b></div><div>Ligações ativas <b>{r.activeConnections}</b></div><div>Média recebida <b>{r.averageReceivedMbps} Mbps</b></div><div>Eventos médios <b>{r.mediumEvents}</b></div></div></Panel></div></>}

function HistoryPage(){const api=useApi("/api/events?limit=250",demoEvents,3000);return <><PageHead page="history" icon={Timer}><Button onClick={api.reload}><ArrowsClockwise/> Atualizar</Button></PageHead><Panel title="AUDITORIA CRONOLÓGICA"><div className="op-timeline">{api.value.map((x,i)=><div className="op-timeline-item" key={`${x.at}-${i}`}><i className={x.level==="ALTA"?"red":x.level.includes("M")?"amber":"cyan"}/><time>{new Date(x.at).toLocaleString()}</time><div><b>{x.title}</b><span>{x.source} · {x.value}</span></div><Badge tone={x.level==="ALTA"?"red":x.level.includes("M")?"amber":"cyan"}>{x.level}</Badge></div>)}</div></Panel></>}

function AlertsPage(){const c=useConfig();return <><PageHead page="alerts" icon={Bell}><Button tone="primary" onClick={c.save}><FloppyDisk/> Guardar alertas</Button></PageHead><div className="op-two"><Panel title="COMPORTAMENTO"><Toggle label="Alertas do painel" description="Apresenta novos eventos em tempo real." checked={c.draft.enableAlerts} onChange={v=>c.setDraft({...c.draft,enableAlerts:v})}/><Toggle label="Aviso sonoro" description="Som apenas quando o painel está aberto." checked={c.draft.alertSound} onChange={v=>c.setDraft({...c.draft,alertSound:v})}/></Panel><Panel title="FILTRO E RETENÇÃO"><div className="op-fields"><label className="op-field"><span>Severidade mínima</span><select value={c.draft.alertMinimumLevel} onChange={e=>c.setDraft({...c.draft,alertMinimumLevel:e.target.value})}><option value="BAIXA">Baixa</option><option value="MEDIA">Média</option><option value="ALTA">Alta</option></select></label><NumberField label="Retenção do histórico" value={c.draft.historyRetentionDays} min={1} max={90} note="dias" onChange={v=>c.setDraft({...c.draft,historyRetentionDays:v})}/></div></Panel></div><Toast message={c.message}/><Panel title="PRÉ-VISUALIZAÇÃO"><div className="op-alert-preview"><Warning/><div><b>Anomalia de rede detetada</b><span>O Sentinel encontrou atividade acima da linha de base.</span></div><Badge tone="amber">MÉDIA</Badge></div></Panel></>}

export function OperationalPage({page,data}){
  if(page==="traffic")return <TrafficPage data={data}/>;
  if(page==="threats")return <ThreatsPage/>;
  if(page==="network")return <NetworkPage/>;
  if(page==="blacklist")return <BlocksPage/>;
  if(page==="rules")return <RulesPage/>;
  if(page==="settings")return <SettingsPage/>;
  if(page==="reports")return <ReportsPage/>;
  if(page==="history")return <HistoryPage/>;
  return <AlertsPage/>;
}
