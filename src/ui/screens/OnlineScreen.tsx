import { useMemo, useState } from 'react';
import { useProfile } from '../../store/profileStore';
import { readPlayers, useOnline } from '../../net/onlineStore';
import { lookFromDesign } from '../../net/onlineRace';
import { usePlayers } from '../../net/players';
import { Avatar } from '../components/PlayerUI';
import { ChatPanel } from '../components/ChatPanel';
import { TRACK_LIST } from '../../data/tracks';
import { Button, Panel, ScreenFrame } from '../components/UI';
import { useCloud } from '../../net/cloud';
import { backend } from '../../net/fb';
import { TRACK_GRADIENT } from './RaceSetupScreen';
import type { TrackId } from '../../types';

export function OnlineScreen() {
  const status = useOnline((s) => s.status);
  const error = useOnline((s) => s.error);
  return (
    <ScreenFrame title="חברים אונליין" icon="🌐">
      <div className="max-w-3xl mx-auto flex flex-col gap-4">
        {status === 'connected' && <FriendsOnline />}
        {(status === 'idle' || status === 'connecting') && <Panel className="p-4 text-center animate-pulse">מתחבר…</Panel>}
        {(status === 'unavailable' || status === 'error') && <ConnectProblem status={status} error={error} />}
      </div>
    </ScreenFrame>
  );
}

function FriendsOnline() {
  const peers = useOnline((s) => s.peers);
  const myInvite = useOnline((s) => s.myInvite);
  const setMyInvite = useOnline((s) => s.setMyInvite);
  const mock = useOnline((s) => s.mock);
  const players = useMemo(() => readPlayers(peers), [peers]);
  const me = players.find((p) => p.isMe);
  const friends = players.filter((p) => !p.isMe);
  const [track, setTrack] = useState<TrackId>('ashdod');

  const invite = (to: string[]) => {
    if (!to.length) return;
    setMyInvite({ id: 'i' + Date.now().toString(36), to, track, laps: 2, at: Date.now() });
  };
  const stateOf = (peer: string) => {
    if (!myInvite || !myInvite.to.includes(peer)) return null;
    const p = players.find((x) => x.peer === peer);
    if (p?.ans?.id === myInvite.id) return p.ans.yes ? 'yes' : 'no';
    return 'wait';
  };

  return (
    <>
      <Panel className="p-4">
        <div className="flex items-center justify-between flex-wrap gap-2">
          <h2 className="font-black text-xl">🟢 מחוברים עכשיו ({friends.length})</h2>
          {friends.length > 1 && <Button size="sm" variant="neon" disabled={!!myInvite} onClick={() => invite(friends.filter((f) => f.st !== 'racing').map((f) => f.peer))}>🏁 הזמן את כולם</Button>}
        </div>
        {mock && <div className="text-xs text-amber-300 mt-1">מצב בדיקה מקומי (חלונות באותו מחשב).</div>}
        {friends.length === 0 && (
          <p className="text-slate-300 mt-3">אף חבר לא מחובר כרגע. ברגע שמישהו יפתח את המשחק — הוא יופיע כאן ותוכל להזמין אותו.</p>
        )}
        <div className="flex flex-col gap-2 mt-3" data-testid="friends-list">
          {friends.map((f) => {
            const st = stateOf(f.peer);
            return (
              <div key={f.peer} className="flex items-center gap-3 rounded-xl bg-slate-900/60 p-2.5">
                {f.look.av ? <Avatar avatar={f.look.av} color={f.look.pc ?? '#35e0ff'} size={40} /> : <span className="text-2xl w-10 text-center">🚚</span>}
                <div className="flex-1 min-w-0">
                  <div className="font-bold truncate" dir="auto">{f.name}</div>
                  <div className="text-xs">{f.st === 'racing' ? <span className="text-amber-300">🏁 במירוץ</span> : <span className="text-emerald-300">● פנוי</span>}</div>
                </div>
                {st === 'wait' && <span className="text-sm text-sky-300 animate-pulse">ממתין…</span>}
                {st === 'yes' && <span className="text-sm text-emerald-300 font-bold">✓ מצטרף!</span>}
                {st === 'no' && <span className="text-sm text-slate-400">לא עכשיו</span>}
                {!st && <Button size="sm" variant="neon" disabled={f.st === 'racing' || !!myInvite} data-testid="invite-friend" onClick={() => invite([f.peer])}>🏁 הזמן למירוץ</Button>}
              </div>
            );
          })}
        </div>
        {myInvite && (
          <div className="mt-3 flex items-center justify-between gap-2 text-sm">
            <span className="text-sky-300">ההזמנה נשלחה — המירוץ יתחיל אוטומטית כשיצטרפו</span>
            <Button size="sm" onClick={() => setMyInvite(null)}>בטל</Button>
          </div>
        )}
      </Panel>

      <Panel className="p-4">
        <div className="text-sm text-sky-200 mb-2">מסלול למירוץ שאתה מזמין</div>
        <div className="grid grid-cols-3 gap-2">
          {TRACK_LIST.map((t) => (
            <button key={t.id} onClick={() => setTrack(t.id)} className={`rounded-xl overflow-hidden border-2 text-center ${track === t.id ? 'border-cyan-300' : 'border-white/10'}`}>
              <div className="h-12 flex items-center justify-center text-2xl" style={{ background: TRACK_GRADIENT[t.id] }}>{t.emoji}</div>
              <div className="text-xs p-1 bg-slate-900/80">{t.nameHe}</div>
            </button>
          ))}
        </div>
      </Panel>

      <Panel className="p-4">
        <h3 className="font-black mb-2">💬 צ׳אט</h3>
        <ChatPanel />
      </Panel>
      {me && <div className="text-center text-xs text-slate-500">אתה מופיע לחברים בשם <span dir="auto">{me.name}</span></div>}
    </>
  );
}

/** Explains why joining failed and what to do — readable by a kid and by the parent. */
function ConnectProblem({ status, error }: { status: string; error: string | null }) {
  const cloudStatus = useCloud((s) => s.status);
  const code = useOnline((s) => s.code);
  const connect = useOnline((s) => s.connect);
  const signedIn = cloudStatus === 'on';
  const retry = () => {
    if (!code) return;
    const p = useProfile.getState();
    const me = usePlayers.getState().me;
    void connect(code, { name: p.playerName, look: { ...lookFromDesign(p.activeDesign()), av: me?.avatar, pc: me?.color }, truck: p.selectedTruck });
  };
  const access = status === 'unavailable' && backend() === 'claude';
  return (
    <Panel className="p-4 border-amber-400/50" >
      <div data-testid="connect-problem">
        <div className="font-black text-amber-300 text-lg">{access ? '🔒 אין גישה לחדרי האונליין' : backend() === 'none' ? '🛠️ האונליין עוד לא מחובר' : '📶 החיבור לשרת נכשל'}</div>
        {access ? (
          <>
            <p className="text-sm text-slate-300 mt-1">אונליין עובד רק למי שמחובר ל־Claude <b>וגם הוזמן לעמוד המשחק</b>. מי שנכנס רק מהקישור הפתוח יכול לשחק נגד המחשב, אבל לא להיכנס לחדרים.</p>
            <ul className="text-sm mt-2 space-y-1">
              <li>{signedIn ? '✅' : '❌'} מחובר לחשבון Claude {signedIn ? '' : '— התחבר (באפליקציית Claude או בדפדפן) ופתח שוב את הקישור'}</li>
              <li>❔ הוזמנת לעמוד — בעל המשחק צריך ללחוץ <b>Share</b> בעמוד המשחק, להוסיף את המייל שלך ולבחור הרשאה <b>Contributor</b> (או Can edit)</li>
            </ul>
          </>
        ) : (
          backend() === 'none'
            ? <p className="text-sm text-slate-300 mt-1">האונליין עוד לא הופעל בגרסה הזו — המשחק עדיין לא מחובר לשרת. בינתיים אפשר לשחק נגד המחשב. (לבעל המשחק: חסרים פרטי החיבור של Firebase.)</p>
            : <p className="text-sm text-slate-300 mt-1">אין חיבור לשרת המשחק — ייתכן שהאינטרנט חלש. נסה שוב בעוד רגע.</p>
        )}
        <div className="flex items-center gap-3 mt-3">
          <Button variant="neon" size="sm" onClick={retry}>🔄 נסה שוב</Button>
          <span className="text-xs text-slate-500" dir="ltr">code: {error ?? 'no-room'} · {signedIn ? 'signed-in' : 'guest'}</span>
        </div>
      </div>
    </Panel>
  );
}
