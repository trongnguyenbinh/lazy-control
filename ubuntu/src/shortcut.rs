use crate::start::{NAME, Outcome};
use crate::texts;
use ashpd::desktop::global_shortcuts::{GlobalShortcuts, NewShortcut};
use futures_util::StreamExt;
use lazy_app::{Engine, t};
use std::sync::Arc;

const TAKE_BACK: &str = "take-back";

pub async fn run(engine: Arc<Engine>) {
    let _ = follow(&engine).await;
}

async fn follow(engine: &Engine) -> Outcome<()> {
    ashpd::register_host_app(NAME.try_into()?).await?;
    let portal = GlobalShortcuts::new().await?;
    let session = portal.create_session(Default::default()).await?;
    let trigger = texts::shortcut(&engine.snapshot().options).replace("Ctrl", "CTRL").replace("Alt", "ALT").replace("Shift", "SHIFT").replace("Super", "LOGO");
    let wanted = NewShortcut::new(TAKE_BACK, t("control.takeBack")).preferred_trigger(trigger.as_str());
    let mut pressed = Box::pin(portal.receive_activated().await?);
    portal.bind_shortcuts(&session, &[wanted], None, Default::default()).await?.response()?;
    while let Some(event) = pressed.next().await {
        if event.shortcut_id() == TAKE_BACK {
            engine.come_home();
        }
    }
    Ok(())
}
