use swarm_discovery::Discoverer;
use std::time::Duration;
fn main() {
    let rt = tokio::runtime::Builder::new_multi_thread().enable_all().build().unwrap();
    let _h1 = Discoverer::new_interactive("cov-test".into(), "host-abc".into())
        .with_txt_attributes([("ticket".into(), Some("xyz".into()))]).unwrap()
        .with_callback(|id, p| println!("[host saw] {id} {p:?}"))
        .spawn(rt.handle()).unwrap();
    let _h2 = Discoverer::new_interactive("cov-test".into(), "viewer-xyz".into())
        .with_callback(|id, p| println!("[viewer saw] {id} {p:?}"))
        .spawn(rt.handle()).unwrap();
    std::thread::sleep(Duration::from_secs(8));
}
