use serde::{Deserialize, Serialize};
use serein_extension_sdk::{Element, EventInvocation, MessageEventKind, Output};

#[derive(Serialize, Deserialize)]
struct Entry { id: String, author: String, text: String }

fn handle(input: EventInvocation) -> Output {
    let mut out = Output::default();
    let mut queue = input.invocation.storage_json::<Vec<Entry>>().ok().flatten().unwrap_or_default();
    match input.invocation.action.as_str() {
        "receive" => {
            let Some(e) = input.message_event else { return out };
            queue.retain(|m| m.id != e.message_id);
            if e.kind == MessageEventKind::Create {
                let Some(author) = e.author_id else { return out };
                queue.push(Entry { id: e.message_id, author, text: e.content.unwrap_or_default().chars().take(400).collect() });
            }
        }
        "test" => {
            let count = queue.iter().filter(|e| e.author == "test").count();
            queue.push(Entry { id: format!("test-{count}"), author: "test".into(), text: "Плагин подключён".into() });
            out.panel = vec![Element::Text { text: "Тест передан в DynamicIsland".into() }];
        }
        _ => return out,
    }
    queue.drain(..queue.len().saturating_sub(8));
    out.set_storage_json(&queue).unwrap();
    out
}
serein_extension_sdk::export!(handle);
