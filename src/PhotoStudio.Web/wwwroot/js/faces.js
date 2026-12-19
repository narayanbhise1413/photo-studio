// Face recognition in the browser (face-api). Photos are never sent to another service.
window.StudioFaces = (function () {
    "use strict";
    const base = "https://cdn.jsdelivr.net/npm/@vladmandic/face-api@1.7.15/";
    let ready = null;

    const script = src => new Promise((ok, fail) => {
        const s = document.createElement("script");
        s.src = src; s.onload = ok; s.onerror = fail;
        document.head.append(s);
    });

    function load() {
        ready ??= (async () => {
            if (!window.faceapi) await script(base + "dist/face-api.js");
            const n = faceapi.nets;
            await Promise.all([n.ssdMobilenetv1, n.faceLandmark68Net, n.faceRecognitionNet].map(x => x.loadFromUri(base + "model")));
        })();
        ready.catch(() => ready = null); // allow another try
        return ready;
    }

    const image = src => new Promise((ok, fail) => {
        const i = new Image();
        i.onload = () => ok(i); i.onerror = fail; i.src = src;
    });

    const detect = img => faceapi.detectAllFaces(img, new faceapi.SsdMobilenetv1Options({ minConfidence: .5 })).withFaceLandmarks().withFaceDescriptors();

    return {
        load, image,
        /** Descriptors (128 numbers) of every face. */
        findAll: async img => (await detect(img)).map(f => [...f.descriptor]),
        /** Descriptor of the biggest face, or null. */
        findMain: async img => {
            const faces = (await detect(img)).sort((a, b) => b.detection.box.area - a.detection.box.area);
            return faces.length ? [...faces[0].descriptor] : null;
        }
    };
})();
