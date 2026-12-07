export async function downloadMemberExport(stream) {
    const data = new Blob([await stream.arrayBuffer()], { type: "application/json" });
    const url = URL.createObjectURL(data);
    const download = document.createElement("a");
    download.href = url;
    download.download = "reppath-member-data.json";
    download.click();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
}
