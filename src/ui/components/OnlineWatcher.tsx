import { useEffect, useMemo, useRef, useState } from 'react';
import { readPlayers, useOnline, PUBLIC_ROOM, type PlayerView } from '../../net/onlineStore';
import { getRoomApi } from '../../net/roomApi';
import { lookFromDesign } from '../../net/onlineRace';
import { usePlayers } from '../../net/players';
import { useProfile } from '../../store/profileStore';
import { useGame } from '../../store/gameStore';
import { TRACKS } from '../../data/tracks';
import { audio } from '../../game/audio/audio';
import { Avatar } from './PlayerUI';
import { Button } from './UI';

/** Who am I, as the other players see me. */
export function myIdentity() {
  const p = useProfile.getState();
  const me = usePlayers.getState().me;
  return { name: p.playerName, look: { ...lookFromDesign(p.activeDesign()), av: me?.avatar, pc: me?.color }, truck: p.selectedTruck };
}

const INVITE_TTL = 60_000;

/**
 * Always-on "friends online" layer:
 *  - joins the shared online space as soon as the game opens (so everyone sees who's on)
 *  - shows incoming race invites on any screen
 *  - the inviter starts the race automatically once friends accept
 *  - everyone in a started race is taken into it
 */
export function OnlineWatcher() {
  const status = useOnline((s) => s.status);
  const peers = useOnline((s) => s.peers);
  const lastRaceId = useOnline((s) => s.lastRaceId);
  const myInvite = useOnline((s) => s.myInvite);
  const screen = useGame((s) => s.screen);
  const playerName = useProfile((s) => s.playerName);
  const account = usePlayers((s) => s.me);
  const [answered, setAnswered] = useState<Set<string>>(() => new Set());
  const startedFor = useRef<string | null>(null);

  // 1. connect once, quietly
  useEffect(() => {
    void getRoomApi().then((api) => {
      if (api && useOnline.getState().status === 'idle') void useOnline.getState().connect(PUBLIC_ROOM, myIdentity());
    });
  }, []);

  // keep name / avatar / status current for the others
  useEffect(() => {
    if (status !== 'connected') return;
    const id = myIdentity();
    useOnline.getState().setPresence({ name: id.name.slice(0, 24), look: id.look, truck: id.truck, st: screen === 'race' ? 'racing' : 'menu' });
  }, [status, screen, playerName, account]);

  const players = useMemo(() => readPlayers(peers), [peers]);
  const me = players.find((p) => p.isMe);

  // 2. follow any race that includes me
  useEffect(() => {
    if (!me || screen === 'race') return;
    const host = players.find((p) => p.race && p.race.id !== lastRaceId && p.race.order.includes(me.peer));
    if (!host?.race) return;
    const race = host.race;
    useOnline.getState().markRaceJoined(race.id);
    const info: Record<string, { name: string; look: PlayerView['look']; truck: PlayerView['truck'] }> = {};
    players.forEach((p) => (info[p.peer] = { name: p.name, look: p.look, truck: p.truck }));
    useGame.getState().startRace({ trackId: race.track, mode: 'online', laps: race.laps, online: { raceId: race.id, order: race.order, myPeer: me.peer, players: info } });
  }, [players, me, lastRaceId, screen]);

  // 3. inviter: start as soon as someone said yes (gives others 3 s to answer too)
  const accepted = myInvite ? players.filter((p) => p.ans?.id === myInvite.id && p.ans.yes && myInvite.to.includes(p.peer)) : [];
  const allAnswered = myInvite ? myInvite.to.every((peer) => !players.some((p) => p.peer === peer) || players.some((p) => p.peer === peer && p.ans?.id === myInvite.id)) : false;
  useEffect(() => {
    if (!myInvite || !me || accepted.length === 0 || startedFor.current === myInvite.id) return;
    const go = () => {
      if (startedFor.current === myInvite.id) return;
      startedFor.current = myInvite.id;
      const fresh = readPlayers(useOnline.getState().peers).filter((p) => p.ans?.id === myInvite.id && p.ans.yes);
      const order = [me.peer, ...fresh.map((p) => p.peer)].slice(0, 6);
      const id = `r${Date.now().toString(36)}${Math.random().toString(36).slice(2, 5)}`;
      useOnline.getState().setPresence({ race: { id, track: myInvite.track, laps: myInvite.laps, order }, go: null, loaded: null });
      useOnline.getState().setMyInvite(null);
    };
    if (allAnswered) go();
    else {
      const t = setTimeout(go, 3000);
      return () => clearTimeout(t);
    }
  }, [myInvite, me, accepted.length, allAnswered]);

  // expire my invite after a minute
  useEffect(() => {
    if (!myInvite) return;
    const t = setTimeout(() => { if (useOnline.getState().myInvite?.id === myInvite.id) useOnline.getState().setMyInvite(null); }, INVITE_TTL);
    return () => clearTimeout(t);
  }, [myInvite]);

  // 4. incoming invite
  const incoming = me && screen !== 'race'
    ? players.find((p) => !p.isMe && p.inv && p.inv.to.includes(me.peer) && Date.now() - p.inv.at < INVITE_TTL && !answered.has(p.inv.id))
    : undefined;
  const lastBeep = useRef<string | null>(null);
  useEffect(() => {
    if (incoming?.inv && lastBeep.current !== incoming.inv.id) {
      lastBeep.current = incoming.inv.id;
      audio.coin();
    }
  }, [incoming]);

  if (!incoming?.inv) return null;
  const inv = incoming.inv;
  const answer = (yes: boolean) => {
    setAnswered((s) => new Set(s).add(inv.id));
    useOnline.getState().setPresence({ ans: { id: inv.id, yes } });
    if (yes) useGame.getState().go('online');
  };
  return (
    <div className="fixed top-3 inset-x-3 z-50 flex justify-center pointer-events-none" data-testid="invite-toast">
      <div className="rounded-2xl p-3 flex items-center gap-3 pointer-events-auto animate-in max-w-md w-full bg-slate-950 border-2 border-cyan-300 shadow-[0_0_30px_rgba(53,224,255,0.6)]">
        {incoming.look.av ? <Avatar avatar={incoming.look.av} color={incoming.look.pc ?? '#35e0ff'} size={44} /> : <span className="text-3xl">🚚</span>}
        <div className="flex-1 min-w-0">
          <div className="font-black truncate" dir="auto">{incoming.name} מזמין אותך למירוץ!</div>
          <div className="text-xs text-sky-300">{TRACKS[inv.track].emoji} {TRACKS[inv.track].nameHe} · {inv.laps} הקפות</div>
        </div>
        <Button size="sm" variant="neon" data-testid="accept-invite" onClick={() => answer(true)}>🏁 הצטרף</Button>
        <Button size="sm" onClick={() => answer(false)}>לא עכשיו</Button>
      </div>
    </div>
  );
}
