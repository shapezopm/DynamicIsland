use super::*;
use std::sync::{Mutex, OnceLock};
use tokio::{
    io::{AsyncReadExt, AsyncWriteExt},
    net::windows::named_pipe::ServerOptions,
    time::{timeout, Duration},
};

#[derive(Clone, PartialEq, serde::Serialize)]
struct State {
    uri: String,
    title: String,
    artist: String,
    liked: bool,
    pending: bool,
}
#[derive(serde::Deserialize)]
struct SetLike {
    uri: String,
    liked: bool,
}
static STATE: Mutex<Option<State>> = Mutex::new(None);
static COMMAND: Mutex<Option<(std::time::Instant, SetLike)>> = Mutex::new(None);
static START: OnceLock<()> = OnceLock::new();

async fn serve() {
    let name = format!(r"\\.\pipe\DynamicIsland.Rustify.{}", std::process::id());
    loop {
        let Ok(mut pipe) = ServerOptions::new()
            .reject_remote_clients(true)
            .first_pipe_instance(true)
            .create(&name)
        else {
            tokio::time::sleep(Duration::from_millis(20)).await;
            continue;
        };
        if pipe.connect().await.is_err() {
            continue;
        }
        let _ = timeout(Duration::from_secs(2), async {
            let mut input = [0u8; 512];
            let size = pipe.read_u16_le().await? as usize;
            if size > input.len() {
                return Ok::<(), std::io::Error>(());
            }
            pipe.read_exact(&mut input[..size]).await?;
            if size > 0 {
                if let Ok(cmd) = serde_json::from_slice::<SetLike>(&input[..size]) {
                    let state = STATE.lock().unwrap();
                    if state
                        .as_ref()
                        .is_some_and(|s| s.uri == cmd.uri && !s.pending && s.liked != cmd.liked)
                    {
                        *COMMAND.lock().unwrap() = Some((std::time::Instant::now(), cmd));
                    }
                }
            }
            let bytes = serde_json::to_vec(&*STATE.lock().unwrap()).unwrap();
            pipe.write_all(&bytes).await?;
            pipe.write_all(b"\n").await?;
            let _ = pipe.read_u8().await;
            Ok(())
        })
        .await;
    }
}

pub fn tick(d: &mut Desk, ctx: &mut Context) {
    START.get_or_init(|| {
        tokio::spawn(serve());
    });
    let audio = d.audio.clone();
    let track = audio
        .now_playing
        .as_ref()
        .filter(|t| t.uri.starts_with("spotify:track:") && t.narration.is_none());
    let ready = d.pages.contains_key(&Route::item(LIKED));
    if let Some((at, cmd)) = COMMAND.lock().unwrap().take() {
        if let Some(t) = track {
            if ready
                && at.elapsed() < Duration::from_secs(2)
                && d.pending.is_none()
                && t.uri == cmd.uri
                && d.saved(&t.uri) != cmd.liked
            {
                d.like(ctx, t);
            }
        }
    }
    let mut slot = STATE.lock().unwrap();
    let Some(t) = track.filter(|_| ready) else {
        *slot = None;
        return;
    };
    let liked = d.saved(&t.uri);
    if let Some(s) = slot.as_mut().filter(|s| s.uri == t.uri) {
        s.liked = liked;
        s.pending = d.pending.is_some();
    } else {
        *slot = Some(State {
            uri: t.uri.clone(),
            title: t.title.clone(),
            artist: t.artist_names.clone(),
            liked,
            pending: d.pending.is_some(),
        });
    }
}
