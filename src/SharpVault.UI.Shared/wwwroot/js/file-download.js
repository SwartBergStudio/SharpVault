// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

const REVOKE_DELAY_MILLISECONDS = 1000;

export async function downloadFile(fileName, contentType, streamReference) {
    const stream = await streamReference.stream();
    const bytes = await new Response(stream).arrayBuffer();
    const url = URL.createObjectURL(new Blob([bytes], { type: contentType }));
    const anchor = document.createElement("a");
    anchor.href = url;
    anchor.download = fileName;
    anchor.hidden = true;
    document.body.append(anchor);
    try {
        anchor.click();
    } finally {
        anchor.remove();
        setTimeout(() => URL.revokeObjectURL(url), REVOKE_DELAY_MILLISECONDS);
    }
}
