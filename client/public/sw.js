const name="homeflow-__BUILD__"
self.addEventListener("install",event=>event.waitUntil(caches.open(name).then(cache=>cache.addAll(["/","/app.js","/styles.css","/house.svg","/icon.svg","/icons.svg","/inter.woff2","/manifest.webmanifest"]))))
self.addEventListener("activate",event=>event.waitUntil(caches.keys().then(keys=>Promise.all(keys.filter(k=>k.startsWith("homeflow-")&&k!==name).map(k=>caches.delete(k))))))
self.addEventListener("fetch",event=>{
 if(event.request.method==="GET" && new URL(event.request.url).origin===self.location.origin && ["/","/app.js","/styles.css","/house.svg","/icon.svg","/icons.svg","/inter.woff2","/manifest.webmanifest"].includes(new URL(event.request.url).pathname))
 event.respondWith(caches.open(name).then(async c=>(await c.match(event.request))||fetch(event.request)))
})
