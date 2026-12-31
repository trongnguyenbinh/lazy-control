"use strict";

const READY_PHOTOS = ["Some", "Ready"];

let photos = null;

function forgetPhotos() {
  photos = null;
  byId("photos-phone").replaceChildren();
  for (const id of ["photos-said", "photos-title", "photos-text"]) byId(id).textContent = "";
  for (const id of ["photos-phone-row", "photos-state", "photos-some"]) byId(id).hidden = true;
}

function showPhotos(data) {
  if (page !== "photos") return;
  photos = data;
  drawPhotos();
}

function drawPhotos() {
  if (!state || !photos) return;
  const { phones, chosen, device, status, canRetry } = photos;
  const isReady = READY_PHOTOS.includes(status);
  const hint = `photos.hint.${status}`;
  drawPhones(phones, chosen);
  byId("photos-state").hidden = false;
  announce(byId("photos-title"), text(`photos.state.${status}`, device));
  announce(byId("photos-text"), canRetry ? text("photos.noConnection") : hint in state.texts ? text(hint, device) : "");
  byId("photos-text").hidden = !byId("photos-text").textContent;
  byId("photos-planned").hidden = byId("photos-later").hidden = !isReady;
  byId("photos-some").hidden = status !== "Some";
  const said = ["photos-title", "photos-text", "photos-some"].map(byId).filter(node => !node.hidden && node.textContent).map(node => node.textContent);
  announce(byId("photos-said"), said.join(". "));
  showPhotosButton(byId("photos-retry"), canRetry);
  showPhotosButton(byId("photos-pair"), status === "NoPhone");
}

function drawPhones(phones, chosen) {
  const select = byId("photos-phone");
  const isSame = select.options.length === phones.length && phones.every(({ address, name }, index) =>
    select.options[index].value === address && select.options[index].textContent === name);
  if (!isSame) select.replaceChildren(...phones.map(({ address, name }) => new Option(name, address)));
  if (chosen) select.value = chosen;
  const isHidden = phones.length < 2;
  if (isHidden && select === document.activeElement) byId("title").focus({ preventScroll: true });
  byId("photos-phone-row").hidden = isHidden;
}

function showPhotosButton(node, isShown) {
  if (!isShown && node === document.activeElement) byId("title").focus({ preventScroll: true });
  node.hidden = !isShown;
}

byId("photos-phone").addEventListener("change", event => send("photosPhone", { address: event.target.value }));
byId("photos-retry").addEventListener("click", () => send("retryPhotos"));
