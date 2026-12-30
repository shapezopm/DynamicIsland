// The installer substitutes a local, desktop-only pairing key.
(() => {
    const secret = "__DYNAMICISLAND_SPOTIFY_KEY__";
    if (!/^[a-f0-9]{64}$/i.test(secret)) return;
    const toHex = bytes => Array.from(new Uint8Array(bytes), x => x.toString(16).padStart(2, "0")).join("").toUpperCase();
    const normalize = value => String(value ?? "").normalize("NFKC").trim().replace(/\s+/gu, " ").toLowerCase();
    const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));

    function current(request) {
        const player = Spicetify.Player;
        const item = player.data?.item;
        const metadata = item?.metadata;
        const key = item?.uri;
        if (!/^spotify:track:[A-Za-z0-9]+$/.test(key ?? "")) return null;
        const title = normalize(item.name ?? metadata?.title);
        const artists = new Set((item.artists ?? []).map(artist => normalize(artist.name)));
        for (const [field, value] of Object.entries(metadata ?? {})) {
            if (/^artist_name(?::\d+)?$/.test(field)) artists.add(normalize(value));
        }
        const artist = normalize(request.artist);
        const credits = artist.split(/,| & | feat\. /u).map(normalize);
        if (!title || title !== normalize(request.title) || !artist ||
            !(artists.has(artist) || credits.every(credit => credit && artists.has(credit)))) return null;
        const duration = player.getDuration() / 1000;
        if (request.duration > 0 && (!(duration > 0) || Math.abs(duration - request.duration) > 3)) return null;
        const liked = player.getHeart();
        return typeof liked === "boolean" ? { service: "Spotify", key, tab: -1, liked, playing: player.isPlaying() } : null;
    }

    async function handle(request) {
        const track = current(request);
        if (!track || !request.target) return track;
        if (request.target.key !== track.key || request.target.service !== track.service || request.target.tab !== track.tab)
            return null;
        if (typeof request.liked !== "boolean" || track.liked === request.liked) return track;
        await Spicetify.Player.setHeart(request.liked);
        for (let attempt = 0; attempt < 20; attempt++) {
            await sleep(100);
            const state = current(request);
            if (state?.key !== track.key) return null;
            if (state.liked === request.liked) return state;
        }
        return null;
    }

    async function connect() {
        if (!globalThis.Spicetify?.Player?.getHeart || !Spicetify.Player.setHeart) {
            setTimeout(connect, 1000);
            return;
        }
        const key = await crypto.subtle.importKey("raw", Uint8Array.from(secret.match(/../g), x => parseInt(x, 16)),
            { name: "HMAC", hash: "SHA-256" }, false, ["sign"]);
        const proof = async (side, challenge) =>
            toHex(await crypto.subtle.sign("HMAC", key, new TextEncoder().encode(side + ":" + challenge)));
        const nonce = toHex(crypto.getRandomValues(new Uint8Array(32)));
        const socket = new WebSocket("ws://127.0.0.1:47616/music/spotify-desktop/");
        let stage = 0;
        let queue = Promise.resolve();
        socket.onopen = () => socket.send(nonce);
        socket.onclose = () => setTimeout(connect, 2500);
        socket.onmessage = ({ data }) => {
            queue = queue.then(async () => {
                const message = JSON.parse(data);
                if (stage === 0) {
                    if (!/^[a-f0-9]{64}$/i.test(message.challenge) ||
                        message.proof !== await proof("server", nonce + message.challenge)) return socket.close();
                    stage = 1;
                    socket.send(await proof("client", nonce + message.challenge));
                } else if (stage === 1) {
                    if (message.ready !== true) return socket.close();
                    stage = 2;
                } else if (typeof message.id === "string") {
                    const track = await handle(message).catch(() => null);
                    if (socket.readyState === WebSocket.OPEN) socket.send(JSON.stringify({ id: message.id, track }));
                }
            }).catch(() => socket.close());
        };
    }
    connect();
})();
