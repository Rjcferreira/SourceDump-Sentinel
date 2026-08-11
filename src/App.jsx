import { useEffect, useMemo, useRef, useState } from "react";
import {
  Waveform, Alarm, ArrowClockwise, Prohibit, Bell, Broadcast, CaretDown,
  ChartLineUp, CheckCircle, CirclesThreePlus, ClockCounterClockwise,
  Cpu, Database, DesktopTower, Fingerprint, Wall, Gear, GlobeHemisphereWest,
  HardDrives, ListMagnifyingGlass, LockKey, Network, PauseCircle, Pulse,
  Crosshair, ShieldCheck, ShieldChevron, ShieldWarning, SlidersHorizontal,
  TerminalWindow, WarningCircle, WifiHigh, PaypalLogo, DiscordLogo, Scales,
  Translate, X,
} from "@phosphor-icons/react";
import { OperationalPage, pageTitles } from "./pages.jsx";
import { languages, useAutomaticTranslation } from "./translations.js";

const nav = [
  ["overview", "Visão geral", Crosshair],
  ["traffic", "Tráfego em tempo real", Waveform],
  ["threats", "Ameaças", ShieldWarning],
  ["network", "Interfaces & Serviços", Network],
  ["blacklist", "Bloqueios", Prohibit],
  ["rules", "Regras & Proteções", ShieldCheck],
  ["settings", "Configuração", Gear],
  ["reports", "Relatórios", ChartLineUp],
  ["history", "Histórico", ClockCounterClockwise],
  ["alerts", "Alertas", Bell],
];

const fallback = {
  mode: "offline", protected: false, admin: false, firewall: false,
  firewallBackend: "Agente desligado", firewallDetail: "Sem ligação ao serviço local", nativeFiltersApplied: 0,
  hostName: "WINDOWS-HOST", os: "Windows Server / Windows 10–11",
  interfaceName: "Deteção automática", localAddress: "A detetar",
  receivedMbps: 0, sentMbps: 0, receivedPps: 0, sentPps: 0, metricMode: "mbps", blockedMbps: 0, activeConnections: 0,
  blockedHosts: 0, uptime: "00d 00h 00m", updatedSeconds: 0,
  allowedPercent: 0, monitoredHosts: 0, exposedServices: 0, events: [],
};

function useTelemetry() {
  const [data, setData] = useState(fallback);
  const [connected, setConnected] = useState(false);
  useEffect(() => {
    let active = true;
    const load = async () => {
      try {
        const res = await fetch("/api/status", { cache: "no-store" });
        if (!res.ok) throw new Error();
        const live = await res.json();
        if (active) { setData(live); setConnected(true); }
      } catch {
        if (active) {
          setConnected(false);
          setData((old) => ({ ...old, mode:"offline", protected:false, updatedSeconds: old.updatedSeconds + 1 }));
        }
      }
    };
    load(); const id = setInterval(load, 1000);
    return () => { active = false; clearInterval(id); };
  }, []);
  return [data, connected, setData];
}

function MiniLogo() {
  return <div className="brand-mark" aria-label="SourceDump SD"><span className="sd-orbit"/><ShieldChevron className="sd-shield" weight="fill" size={43}/><span className="sd-glyph"><i>(</i><b>SD</b><i>)</i></span><span className="sd-glint"/></div>;
}

function LegalModal({open,onClose}){
  if(!open)return null;
  return <div className="legal-modal" role="presentation" onMouseDown={e=>{if(e.target===e.currentTarget)onClose()}}><section className="legal-dialog" role="dialog" aria-modal="true" aria-labelledby="legal-title"><header><div><small>LICENÇA DE DISTRIBUIÇÃO GRATUITA</small><h2 id="legal-title">Termos e direitos</h2></div><button onClick={onClose} aria-label="Fechar"><X/></button></header><div className="legal-owner"><MiniLogo/><div><b>SourceDump Store</b><span>SourceDump Sentinel · Copyright © 2026</span></div></div><div className="legal-scroll"><div className="legal-alert"><b>Distribuição gratuita obrigatória</b><p>Este software é disponibilizado gratuitamente. É expressamente proibido vender, alugar, sublicenciar mediante pagamento, colocar atrás de paywall ou cobrar pelo acesso a cópias deste software.</p></div><h3>1. Autorização concedida</h3><p>É permitida a utilização do software em servidores próprios e a redistribuição gratuita de cópias, desde que estes termos, os créditos à SourceDump Store e os avisos de direitos sejam mantidos integralmente.</p><h3>2. Restrições</h3><ul><li>Não vender, revender ou incluir o software como componente pago de um pacote.</li><li>Não remover ou ocultar créditos, avisos, links, identidade do projeto ou estes termos.</li><li>Não alegar autoria original nem apresentar o software como criação própria.</li></ul><h3>3. Modificações e redistribuição</h3><p>Modificações para uso próprio são permitidas. Versões modificadas só podem ser redistribuídas gratuitamente, devem identificar claramente as alterações e conservar este aviso.</p><h3>4. Doações</h3><p>As doações são opcionais e apoiam apenas o projeto. Não compram o software, não transferem direitos de autor e não concedem exclusividade.</p><h3>5. Ausência de garantia</h3><p>O software é fornecido tal como está, sem garantia de disponibilidade, adequação, ausência de erros ou proteção absoluta contra ataques.</p><div className="legal-law"><b>ENQUADRAMENTO JURÍDICO DA UNIÃO EUROPEIA</b><p>Programas de computador e defesa dos direitos de propriedade intelectual.</p><div><a href="https://eur-lex.europa.eu/legal-content/PT/TXT/?uri=CELEX:32009L0024" target="_blank" rel="noopener noreferrer">Diretiva 2009/24/CE · Artigos 1.º, 2.º, 4.º e 7.º</a><a href="https://eur-lex.europa.eu/eli/dir/2004/48/oj" target="_blank" rel="noopener noreferrer">Diretiva 2004/48/CE · Artigos 9.º, 11.º e 13.º</a></div></div></div><footer><span>Uso gratuito · Revenda proibida · Créditos obrigatórios</span><button className="legal-accept" onClick={onClose}>Compreendi</button></footer></section></div>;
}

function TrafficChart({ data }) {
  const canvas = useRef(null);
  const history = useRef([]);
  useEffect(() => {
    const pps=data.metricMode==="pps";
    if(data.history?.length){history.current=data.history.slice(-72).map(x=>({at:x.at,inbound:pps?(x.receivedPps||0):(x.receivedMbps||0),outbound:pps?(x.sentPps||0):(x.sentMbps||0),rejected:pps?0:(x.blockedMbps||0)}))}
    const c=canvas.current, ctx=c?.getContext("2d"); if(!ctx) return;
    const dpr=devicePixelRatio||1, rect=c.getBoundingClientRect();
    c.width=rect.width*dpr; c.height=rect.height*dpr; ctx.scale(dpr,dpr);
    const w=rect.width,h=rect.height,p={l:46,r:18,t:20,b:32}; ctx.clearRect(0,0,w,h);
    ctx.strokeStyle="#1b2831";ctx.lineWidth=1;ctx.fillStyle="#8292a2";ctx.font="11px Inter, sans-serif";
    const peak=Math.max(1,...history.current.map(v=>Math.max(v.inbound,v.outbound,v.rejected)))*1.15;
    for(let i=0;i<5;i++){const y=p.t+(h-p.t-p.b)*i/4;ctx.beginPath();ctx.moveTo(p.l,y);ctx.lineTo(w-p.r,y);ctx.stroke();ctx.fillText(`${(peak*(1-i/4)).toFixed(1)}`,4,y+4)}
    for(let i=0;i<5;i++){const x=p.l+(w-p.l-p.r)*i/4;ctx.beginPath();ctx.moveTo(x,p.t);ctx.lineTo(x,h-p.b);ctx.stroke();const row=history.current[Math.round((history.current.length-1)*i/4)];ctx.fillText(row?.at?new Date(row.at).toLocaleTimeString([], {hour:"2-digit",minute:"2-digit",second:"2-digit"}):"--:--",x-19,h-9)}
    const draw=(key,color,fill)=>{const pts=history.current;if(pts.length<2)return;ctx.beginPath();pts.forEach((v,i)=>{const x=p.l+(w-p.l-p.r)*i/(pts.length-1);const y=p.t+(h-p.t-p.b)*(1-v[key]/peak);i?ctx.lineTo(x,y):ctx.moveTo(x,y)});ctx.strokeStyle=color;ctx.lineWidth=1.35;ctx.stroke();if(fill){ctx.lineTo(w-p.r,h-p.b);ctx.lineTo(p.l,h-p.b);ctx.closePath();const g=ctx.createLinearGradient(0,p.t,0,h-p.b);g.addColorStop(0,fill);g.addColorStop(1,"rgba(0,0,0,0)");ctx.fillStyle=g;ctx.fill()}};
    draw("inbound","#19cdf7","rgba(0,184,230,.22)"); draw("outbound","#8a98a5"); draw("rejected","#f5ae12","rgba(245,174,18,.17)");
    ctx.setLineDash([4,4]);ctx.strokeStyle="#16cdf4";ctx.beginPath();ctx.moveTo(w-p.r-3,p.t);ctx.lineTo(w-p.r-3,h-p.b);ctx.stroke();ctx.setLineDash([]);
  }, [data]);
  return <canvas ref={canvas} className="traffic-canvas" aria-label="Gráfico de tráfego em tempo real"/>;
}

function Ring({value=98, label="COBERTURA"}) { return <div className="ring" style={{"--value": `${value*3.6}deg`}}><div><strong>{value}%</strong><span>{label}</span></div></div> }

function Stat({label,value,unit,delta,tone="cyan"}) {return <div className="stat"><span>{label}</span><div><strong>{value}</strong>{unit&&<em>{unit}</em>}</div><small className={tone}>{delta}</small></div>}

function ShellCard({title, action, children, className=""}) {return <section className={`panel ${className}`}><header><b>{title}</b>{action}</header>{children}</section>}

function Overview({data, connected, onNavigate}) {
  const protectedNow=data.protected;
  const pps=data.metricMode==="pps", trafficValue=pps?data.receivedPps:data.receivedMbps, trafficUnit=pps?"PPS":"Mbps";
  return <>
    <div className="metric-row">
      <Stat label="TRÁFEGO OBSERVADO" value={trafficValue} unit={trafficUnit} delta={pps?"contagem nativa de pacotes":"contagem nativa de bytes"}/>
      <Stat label="TRÁFEGO REJEITADO" value={data.blockedMbps} unit="Mbps" delta="anomalias confirmadas"/>
      <Stat label="LIGAÇÕES ATIVAS" value={data.activeConnections.toLocaleString("pt-PT")} delta="todas as interfaces"/>
      <Stat label="HOSTS BLOQUEADOS" value={data.blockedHosts} delta="regras temporárias"/>
      <Stat label="MODO DE DEFESA" value={protectedNow?"ATIVO":"PENDENTE"} delta={protectedNow?"Windows Firewall protegida":"aprendizagem em curso"} tone={protectedNow?"green":"amber"}/>
    </div>
    <ShellCard title="TRÁFEGO DE REDE EM TEMPO REAL" className="chart-card" action={<div className="legend"><i className="cyan-dot"/>Recebido <i className="gray-dot"/>Enviado {!pps&&<><i className="amber-dot"/>Rejeitado</>} <span className="unit">{trafficUnit} <CaretDown/></span></div>}><TrafficChart data={data}/></ShellCard>
    <div className="lower-grid">
      <ShellCard title="FEED DE AMEAÇAS" action={<button className="link-btn" onClick={()=>onNavigate("threats")}>Ver todas</button>}>
        <div className="event-list">{data.events.map((e,i)=><div className="event" key={i}><i className={`severity s-${e.level.toLowerCase()}`}/><b>{e.level}</b><div><strong>{e.title}</strong><span>{e.source}</span></div><aside><strong>{e.value}</strong><span>{e.ago}</span></aside></div>)}</div>
        <button className="card-footer" onClick={()=>onNavigate("rules")}>Configurar deteção <CaretDown/></button>
      </ShellCard>
      <ShellCard title="POSTURA DE SEGURANÇA">
        <div className="health"><Ring value={data.allowedPercent?.toFixed?.(0) ?? 94} label="COBERTURA"/><div className="health-key"><span><i className="cyan-dot"/>Monitorizados <b>{data.monitoredHosts}</b></span><span><i className="amber-dot"/>Serviços expostos <b>{data.exposedServices}</b></span><span><i className="red-dot"/>Bloqueados <b>{data.blockedHosts}</b></span></div></div>
        <div className="checks"><div title={data.firewallDetail}><span><Wall/> Motor de filtragem</span><b className={data.firewall?"ok":"bad"}>{data.firewallBackend||"Indisponível"}</b></div><div><span><Fingerprint/> Administrador</span><b className={data.admin?"ok":"bad"}>{data.admin?"Confirmado":"Necessário"}</b></div><div><span><Network/> Interface</span><b className="ok">Detetada</b></div></div>
      </ShellCard>
      <div className="stack">
        <ShellCard title="ESTADO DO HOST">
          <div className="host-state"><div><span>NOME</span><b>{data.hostName}</b></div><div><span>INTERFACE</span><b className="cyan">{data.interfaceName}</b></div><div><span>ENDEREÇO LOCAL</span><b>{data.localAddress}</b></div><div><span>FONTE</span><b className={connected?"ok":"bad"}>{connected?"Agente real":"Offline"}</b></div></div>
        </ShellCard>
        <ShellCard title="ORIGENS MAIS ATIVAS">
          <table><thead><tr><th>ORIGEM</th><th>EVENTOS</th><th>RISCO</th></tr></thead><tbody>{(data.topSources||[]).map(x=><tr key={x.address}><td>{x.address}</td><td>{x.events}</td><td><span className={`risk ${x.risk}`}>{x.risk}</span></td></tr>)}{!(data.topSources||[]).length&&<tr><td colSpan="3">Nenhuma origem remota observada.</td></tr>}</tbody></table>
        </ShellCard>
      </div>
    </div>
  </>
}

export function App(){
  const [page,setPage]=useState("overview"); const [data,connected,setData]=useTelemetry();
  const [language,setLanguage]=useState(()=>{try{return localStorage.getItem("sentinel-language")||"pt"}catch{return "pt"}});const [legalOpen,setLegalOpen]=useState(false);const shellRef=useRef(null);
  useAutomaticTranslation(language,shellRef);useEffect(()=>{try{localStorage.setItem("sentinel-language",language)}catch{}},[language]);
  const title=page==="overview"?"Visão geral":pageTitles[page];
  const canActivate=connected&&data.admin&&data.firewall&&data.learningComplete;
  const activate=async()=>{try{const response=await fetch("/api/control/activate",{method:"POST"});if(!response.ok){if(!connected)setData(d=>({...d,protected:true,mode:"active"}));return}setData(d=>({...d,protected:true,mode:"active"}))}catch{if(!connected)setData(d=>({...d,protected:true,mode:"active"}))}};
  const standby=async()=>{try{await fetch("/api/control/standby",{method:"POST"})}catch{} setData(d=>({...d,protected:false,mode:"learning"}))};
  return <div className="app-shell" ref={shellRef}>
    <aside className="sidebar"><div className="brand"><MiniLogo/><div><strong>SENTINEL</strong><span>SOURCEDUMP DEFENSE SYSTEM</span></div></div><p className="nav-label">CENTRO DE COMANDO</p><nav>{nav.map(([id,label,Icon])=><button key={id} className={page===id?"active":""} onClick={()=>setPage(id)}><Icon size={19}/><span>{label}</span></button>)}</nav><p className="nav-label system">SISTEMA</p><div className="system-list"><div><CheckCircle/><span>Estado</span><b className={data.protected?"ok":connected?"amber":"bad"}>{data.protected?"Protegido":connected?"Pendente":"Offline"}</b></div><div><ShieldCheck/><span>Motor</span><b title={data.firewallDetail}>{data.firewallBackend||"A detetar"}</b></div><div><CirclesThreePlus/><span>Agentes</span><b>{Object.values(data.agents||{}).filter(Boolean).length} / 3</b></div><div><ArrowClockwise/><span>Atualização</span><b>{data.updatedSeconds}s</b></div></div><div className="defense-card"><p>DEFESA DO HOST</p><div><Ring value={data.protected?98:connected?72:0} label={data.protected?"EFICÁCIA":connected?"PRONTIDÃO":"OFFLINE"}/><ul><li><i className="cyan-dot"/>Observado <b>{data.metricMode==="pps"?`${data.receivedPps} P`:`${data.receivedMbps} M`}</b></li><li><i className="amber-dot"/>Rejeitado <b>{data.blockedMbps} M</b></li><li><i className="green-dot"/>Motor <b>{data.protected?"Ativo":connected?"Pendente":"Offline"}</b></li></ul></div></div></aside>
    <main className="workspace"><header className="topbar"><div className="top-status"><h1>{title}</h1><span className={data.protected?"online":"pending"}><i/>{!connected?"Agente local desligado":data.protected?"Proteção ativa":data.learningRemainingSeconds>0?`Aprendizagem: ${Math.ceil(data.learningRemainingSeconds/60)} min restantes`:"Configuração pendente"}</span></div><div className="topbar-tools"><div className="community-actions"><button className="community-btn legal" onClick={()=>setLegalOpen(true)} title="Termos e direitos"><Scales/><span>Termos e direitos</span></button><a className="community-btn paypal" href="https://www.paypal.com/paypalme/rjota" target="_blank" rel="noopener noreferrer" title="Apoiar projeto"><PaypalLogo weight="fill"/><span>Apoiar projeto</span></a><a className="community-btn discord" href="https://discord.gg/STtX2ygD8C" target="_blank" rel="noopener noreferrer" title="Discord"><DiscordLogo weight="fill"/><span>Discord</span></a><label className="language-picker" title="Idioma"><Translate/><select aria-label="Idioma" value={language} onChange={e=>setLanguage(e.target.value)}>{languages.map(([code,label])=><option value={code} key={code}>{label}</option>)}</select></label></div><div className="actions"><button className="primary" onClick={activate} disabled={!data.protected&&!canActivate} title={canActivate?"Ativar o motor defensivo":"A pré-verificação ainda não terminou"}><ShieldCheck/>{data.protected?"Proteção ativa":canActivate?"Ativar proteção":"A validar sistema"}</button><button onClick={standby}><PauseCircle/>Modo seguro</button><button><Alarm/>Últimos 15 min<CaretDown/></button></div></div></header><div className="content">{page==="overview"?<Overview data={data} connected={connected} onNavigate={setPage}/>:<OperationalPage page={page} data={data}/>}</div><footer><span>© 2026 SourceDump Sentinel — proteção defensiva para Windows</span><span>Versão 0.4.3 <i className={connected?"green-dot":"amber-dot"}/></span></footer></main><LegalModal open={legalOpen} onClose={()=>setLegalOpen(false)}/>
  </div>;
}
