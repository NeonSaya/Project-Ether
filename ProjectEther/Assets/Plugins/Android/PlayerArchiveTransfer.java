package com.nyaon.projectether;

import android.app.Activity;
import android.content.ContentResolver;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.res.AssetFileDescriptor;
import android.database.Cursor;
import android.net.Uri;
import android.os.Build;
import android.os.ParcelFileDescriptor;
import android.os.SystemClock;
import android.provider.DocumentsContract;
import android.provider.OpenableColumns;
import android.system.Os;
import android.system.OsConstants;
import android.system.StructStat;
import android.util.Base64;
import android.util.Log;

import java.io.File;
import java.io.FileDescriptor;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.Locale;
import java.util.UUID;
import java.util.zip.ZipFile;

/** 备份文件的系统选择器和复制回执，独立于谱面导入。 */
public final class PlayerArchiveTransfer
{
    private static final String TAG = "PlayerArchiveTransfer";
    private static final String PREFS = "player_archive_transfer";
    private static final String PICKING = "picking";
    private static final String COPYING = "copying";
    private static final String SUCCEEDED = "succeeded";
    private static final String FAILED = "failed";
    private static final String CANCELLED = "cancelled";
    private static final String IMPORT = "import";
    private static final String EXPORT = "export";
    private static final int FIRST_REQUEST = 18100;
    private static final int LAST_REQUEST = 32767;
    private static final long PICK_TIMEOUT_MS = 10L * 60 * 1000;
    private static final long COPY_TIMEOUT_MS = 5L * 60 * 1000;
    private static final long MAX_ZIP_BYTES = 76L * 1024 * 1024;
    private static final int MAX_DISPLAY_NAME_BYTES = 144;

    // Activity 重建时复制线程仍继续。进程重建后可识别已中断的复制。
    private static int workerRequest;
    // commit 失败时，内存可能已经变化。当前进程拒绝把这些写入当成持久回执。
    private static int unconfirmedResultRequest;
    private static int ignoredRequest;

    private PlayerArchiveTransfer() {}

    public static boolean startImport(Activity activity, String persistentPath)
    {
        return start(activity, persistentPath, null, IMPORT);
    }

    public static boolean startExport(Activity activity, String persistentPath, String fullZipPath)
    {
        return start(activity, persistentPath, fullZipPath, EXPORT);
    }

    private static synchronized boolean start(Activity activity, String persistentPath,
                                              String fullZipPath, String kind)
    {
        Context app = activity.getApplicationContext();
        SharedPreferences prefs = preferences(app);
        int last = prefs.getInt("request", FIRST_REQUEST - 1);
        if (prefs.contains("state") && last != ignoredRequest)
            return false;

        boolean exporting = EXPORT.equals(kind);
        String fileName = "";
        try
        {
            File folder = backupDirectory(app, persistentPath, false);
            if (exporting)
            {
                File supplied = new File(fullZipPath);
                if (!new File(persistentPath, "PlayerBackups").equals(supplied.getParentFile()))
                    throw new IOException("快照不在备份目录内");
                fileName = requireSource(folder, new File(folder, supplied.getName())).getName();
            }
        }
        catch (Exception failure)
        {
            logFailure(failure);
            return false;
        }

        Intent intent = new Intent(exporting ? Intent.ACTION_CREATE_DOCUMENT : Intent.ACTION_OPEN_DOCUMENT);
        intent.addCategory(Intent.CATEGORY_OPENABLE);
        intent.setType("application/zip");
        intent.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
        if (exporting)
        {
            intent.addFlags(Intent.FLAG_GRANT_WRITE_URI_PERMISSION);
            intent.putExtra(Intent.EXTRA_TITLE, fileName);
        }

        int request = last >= FIRST_REQUEST && last < LAST_REQUEST ? last + 1 : FIRST_REQUEST;
        if (!commit(prefs.edit().putInt("request", request).putString("kind", kind)
                .putString("source", fileName).putString("state", PICKING)
                .putLong("started", SystemClock.elapsedRealtime()).remove("path")))
        {
            clear(prefs);
            return false;
        }
        unconfirmedResultRequest = 0;
        ignoredRequest = 0;

        try
        {
            activity.runOnUiThread(() ->
            {
                try
                {
                    launchPicker(activity, prefs, intent, request);
                }
                catch (RuntimeException failure)
                {
                    logFailure(failure);
                    failIfCurrent(prefs, request, PICKING);
                }
            });
        }
        catch (RuntimeException failure)
        {
            logFailure(failure);
            clear(prefs);
            return false;
        }
        return true;
    }

    private static synchronized void launchPicker(Activity activity, SharedPreferences prefs, Intent intent, int request)
    {
        if (isCurrent(prefs, request, PICKING))
        {
            if (activity.isFinishing() || activity.isDestroyed())
                throw new IllegalStateException("文件选择器已失去所属 Activity");
            activity.startActivityForResult(intent, request);
        }
    }

    static synchronized boolean onActivityResult(Activity activity, int request, int result, Intent data)
    {
        if (request < FIRST_REQUEST || request > LAST_REQUEST)
            return false;

        Context app = activity.getApplicationContext();
        SharedPreferences prefs = preferences(app);
        if (!isCurrent(prefs, request, PICKING))
            return true;

        if (result == Activity.RESULT_CANCELED)
        {
            finish(prefs, CANCELLED, "");
            return true;
        }

        Uri uri = data == null ? null : data.getData();
        if (result != Activity.RESULT_OK || !isContentUri(uri))
        {
            finish(prefs, FAILED, "");
            return true;
        }

        if (!commit(prefs.edit().putString("state", COPYING)
                .putLong("started", SystemClock.elapsedRealtime())))
        {
            finish(prefs, FAILED, "");
            return true;
        }

        workerRequest = request;
        String kind = prefs.getString("kind", "");
        String source = prefs.getString("source", "");
        try
        {
            new Thread(() -> transfer(app, prefs, request, kind, source, uri), "player-archive-copy").start();
        }
        catch (RuntimeException failure)
        {
            workerRequest = 0;
            logFailure(failure);
            finish(prefs, FAILED, "");
        }
        return true;
    }

    public static synchronized String poll(Context context)
    {
        SharedPreferences prefs = preferences(context);
        int request = prefs.getInt("request", 0);
        String state = prefs.getString("state", "");
        if (request == ignoredRequest || state.isEmpty())
            return "";

        String kind = prefs.getString("kind", "");
        if (request == unconfirmedResultRequest)
            state = FAILED;
        if (PICKING.equals(state) || COPYING.equals(state))
        {
            boolean copying = COPYING.equals(state);
            if ((!copying || workerRequest == request)
                    && !hasExpired(prefs, copying ? COPY_TIMEOUT_MS : PICK_TIMEOUT_MS))
                return kind + "|pending|";
            state = FAILED;
        }

        // 回执双方没有确认协议。先持久化消费，再把终态交给 Unity，防止重启后重复交付。
        String path = SUCCEEDED.equals(state) ? prefs.getString("path", "") : "";
        return clear(prefs) ? kind + "|" + state + "|" + path : kind + "|failed|";
    }

    private static SharedPreferences preferences(Context context)
    {
        return context.getSharedPreferences(PREFS, Context.MODE_PRIVATE);
    }

    private static boolean isCurrent(SharedPreferences prefs, int request, String state)
    {
        return request != ignoredRequest && prefs.getInt("request", 0) == request
                && state.equals(prefs.getString("state", ""));
    }

    private static boolean hasExpired(SharedPreferences prefs, long timeout)
    {
        long elapsed = SystemClock.elapsedRealtime() - prefs.getLong("started", 0);
        return elapsed < 0 || elapsed >= timeout;
    }

    private static void finish(SharedPreferences prefs, String state, String path)
    {
        if (!commit(prefs.edit().putString("state", state).putString("path", path).remove("source")))
        {
            unconfirmedResultRequest = prefs.getInt("request", 0);
            Log.w(TAG, "无法持久化备份传输结果");
        }
    }

    private static boolean clear(SharedPreferences prefs)
    {
        if (commit(prefs.edit().remove("state").remove("kind").remove("path").remove("source").remove("started")))
            return true;

        // 当前页面只报告一次失败。下次显式操作会重新登记，轮询不重复写入。
        ignoredRequest = prefs.getInt("request", 0);
        Log.w(TAG, "无法持久化备份传输结果的消费状态");
        return false;
    }

    private static boolean commit(SharedPreferences.Editor editor)
    {
        try
        {
            return editor.commit();
        }
        catch (RuntimeException failure)
        {
            logFailure(failure);
            return false;
        }
    }

    private static synchronized void failIfCurrent(SharedPreferences prefs, int request, String phase)
    {
        if (isCurrent(prefs, request, phase))
            finish(prefs, FAILED, "");
    }

    private static void transfer(Context app, SharedPreferences prefs, int request,
                                 String kind, String source, Uri uri)
    {
        try
        {
            if (IMPORT.equals(kind))
                importZip(app, prefs, request, uri);
            else if (EXPORT.equals(kind))
                exportZip(app, prefs, request, source, uri);
            else
                throw new IOException("未知的传输操作");
        }
        catch (Exception failure)
        {
            logFailure(failure);
            failIfCurrent(prefs, request, COPYING);
        }
        finally
        {
            synchronized (PlayerArchiveTransfer.class)
            {
                if (workerRequest == request)
                    workerRequest = 0;
            }
        }
    }

    private static void importZip(Context app, SharedPreferences prefs, int request, Uri uri) throws Exception
    {
        ContentResolver resolver = app.getContentResolver();
        DocumentInfo document = queryZipInfo(resolver, uri);
        long reportedSize = document.size;
        if (reportedSize >= 0)
            requireSize(reportedSize);
        File folder = backupDirectory(app, null, true);
        File temporary = File.createTempFile("Ether-transfer-", ".tmp", folder);
        try
        {
            try (AssetFileDescriptor asset = resolver.openAssetFileDescriptor(uri, "r"))
            {
                if (asset == null)
                    throw new IOException("无法读取选中的文档");
                long expected = asset.getLength();
                if (expected >= 0 && reportedSize >= 0 && expected != reportedSize)
                    throw new IOException("文档长度不一致");
                if (expected < 0)
                    expected = reportedSize;

                try (InputStream in = asset.createInputStream(); FileOutputStream out = new FileOutputStream(temporary))
                {
                    copyBounded(in, out, expected, () -> requireActiveCopy(prefs, request));
                    out.getFD().sync();
                }
            }

            requireZipEnvelope(temporary);
            synchronized (PlayerArchiveTransfer.class)
            {
                requireActiveCopy(prefs, request);
                backupDirectory(app, null, false);
                File dest = new File(folder, "Ether-import-" + UUID.randomUUID() + document.displaySuffix + ".zip");
                if (Build.VERSION.SDK_INT >= 26)
                    Files.move(temporary.toPath(), dest.toPath());
                else if (dest.exists() || !temporary.renameTo(dest))
                    throw new IOException("无法完成导入文件的写入");
                finish(prefs, SUCCEEDED, dest.getName());
            }
        }
        finally
        {
            if (temporary.exists() && !temporary.delete())
                Log.w(TAG, "无法删除备份导入的临时文件");
        }
    }

    private static void exportZip(Context app, SharedPreferences prefs, int request,
                                  String sourceName, Uri uri) throws Exception
    {
        if (!DocumentsContract.isDocumentUri(app, uri))
            throw new IOException("无效的另存文档");

        File folder = backupDirectory(app, null, false);
        File source = requireSource(folder, new File(folder, sourceName));
        ContentResolver resolver = app.getContentResolver();
        FileDescriptor fd = Os.open(source.getPath(), OsConstants.O_RDONLY | OsConstants.O_NOFOLLOW | OsConstants.O_NONBLOCK, 0);
        try
        {
            StructStat snapshot = Os.fstat(fd);
            if (!OsConstants.S_ISREG(snapshot.st_mode) || snapshot.st_nlink != 1)
                throw new IOException("快照不是普通文件");
            requireSize(snapshot.st_size);
            requireZipEnvelope(source);
            requireUnchanged(fd, source, snapshot);
            requireActiveCopy(prefs, request);

            // 以非截断模式打开。空描述符无法证明文档归本次创建，失败时不按 URI 删除。
            try (ParcelFileDescriptor document = resolver.openFileDescriptor(uri, "rw"))
            {
                if (document == null)
                    throw new IOException("无法写入另存文档");
                FileDescriptor destination = document.getFileDescriptor();
                StructStat target = Os.fstat(destination);
                if (!OsConstants.S_ISREG(target.st_mode) || target.st_nlink != 1 || target.st_size != 0)
                    throw new IOException("另存文档不可安全写入");

                try (InputStream in = new ParcelFileDescriptor.AutoCloseInputStream(ParcelFileDescriptor.dup(fd));
                     FileOutputStream out = new ParcelFileDescriptor.AutoCloseOutputStream(document))
                {
                    long bytes = copyBounded(in, out, snapshot.st_size, () -> requireActiveCopy(prefs, request));
                    out.getFD().sync();
                    if (Os.fstat(destination).st_size != bytes)
                        throw new IOException("另存文档的写入长度不一致");
                    requireUnchanged(fd, source, snapshot);
                }
            }
        }
        finally
        {
            Os.close(fd);
        }

        synchronized (PlayerArchiveTransfer.class)
        {
            requireActiveCopy(prefs, request);
            finish(prefs, SUCCEEDED, "");
        }
    }

    private static void requireUnchanged(FileDescriptor fd, File path, StructStat original) throws Exception
    {
        StructStat current = Os.fstat(fd);
        StructStat entry = Os.lstat(path.getPath());
        if (!OsConstants.S_ISREG(entry.st_mode) || entry.st_nlink != 1 || entry.st_dev != original.st_dev
                || entry.st_ino != original.st_ino || current.st_size != original.st_size
                || current.st_mtime != original.st_mtime)
            throw new IOException("传输期间快照发生变化");
    }

    private static boolean isContentUri(Uri uri)
    {
        return uri != null && "content".equals(uri.getScheme()) && uri.getAuthority() != null
                && !uri.getAuthority().isEmpty();
    }

    private static File backupDirectory(Context app, String persistentPath, boolean create) throws IOException
    {
        File external = app.getExternalFilesDir(null);
        if (external == null)
            throw new IOException("应用存储不可用");
        File root = external.getCanonicalFile();
        if (persistentPath != null && !root.equals(new File(persistentPath).getCanonicalFile()))
            throw new IOException("持久数据目录与应用存储不一致");

        File folder = new File(root, "PlayerBackups");
        if (!folder.equals(folder.getCanonicalFile()))
            throw new IOException("备份目录不能是链接");
        if (create && !folder.isDirectory() && !folder.mkdirs() && !folder.isDirectory())
            throw new IOException("无法创建备份目录");
        if ((create || folder.exists()) && (!folder.isDirectory() || !folder.equals(folder.getCanonicalFile())))
            throw new IOException("备份路径不是普通目录");
        return folder;
    }

    private static File requireSource(File folder, File source) throws Exception
    {
        if (!folder.equals(source.getParentFile()) || !isZipName(source.getName())
                || !source.equals(source.getCanonicalFile()))
            throw new IOException("快照不在备份目录内，或不是普通 ZIP 文件");
        StructStat entry = Os.lstat(source.getPath());
        if (!OsConstants.S_ISREG(entry.st_mode) || entry.st_nlink != 1)
            throw new IOException("快照不能是链接或特殊文件");
        requireSize(entry.st_size);
        return source;
    }

    private static boolean isZipName(String name)
    {
        return name.toLowerCase(Locale.ROOT).endsWith(".zip");
    }

    private static final class DocumentInfo
    {
        final long size;
        final String displaySuffix;

        DocumentInfo(long size, String displaySuffix)
        {
            this.size = size;
            this.displaySuffix = displaySuffix;
        }
    }

    private static DocumentInfo queryZipInfo(ContentResolver resolver, Uri uri) throws IOException
    {
        String[] columns = { OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE };
        try (Cursor cursor = resolver.query(uri, columns, null, null, null))
        {
            if (cursor == null || !cursor.moveToFirst())
                return new DocumentInfo(-1, "");

            int nameIndex = cursor.getColumnIndex(OpenableColumns.DISPLAY_NAME);
            String name = nameIndex < 0 || cursor.isNull(nameIndex) ? null : cursor.getString(nameIndex);
            if (name != null && !isZipName(name))
                throw new IOException("选中的文档不是 ZIP 文件");

            int sizeIndex = cursor.getColumnIndex(OpenableColumns.SIZE);
            long size = sizeIndex < 0 || cursor.isNull(sizeIndex) ? -1 : cursor.getLong(sizeIndex);
            return new DocumentInfo(size, displayNameSuffix(name));
        }
    }

    private static String displayNameSuffix(String zipName)
    {
        if (zipName == null)
            return "";

        // 名称只供显示。路径中的后缀使用 Base64URL，完整文件名最多 246 字节。
        int stemEnd = zipName.length() - 4;
        int bytes = 4;
        StringBuilder safe = new StringBuilder();
        for (int i = 0; i < stemEnd;)
        {
            int codePoint = zipName.codePointAt(i);
            i += Character.charCount(codePoint);
            int type = Character.getType(codePoint);
            if (type == Character.CONTROL || type == Character.FORMAT || type == Character.SURROGATE
                    || type == Character.LINE_SEPARATOR || type == Character.PARAGRAPH_SEPARATOR)
                continue;
            if (codePoint == '<' || codePoint == '>' || codePoint == '/' || codePoint == '\\')
                codePoint = '_';

            int length = codePoint <= 0x7f ? 1 : codePoint <= 0x7ff ? 2 : codePoint <= 0xffff ? 3 : 4;
            if (bytes + length > MAX_DISPLAY_NAME_BYTES)
                break;
            safe.appendCodePoint(codePoint);
            bytes += length;
        }

        String stem = safe.toString().trim();
        if (stem.isEmpty())
            return "";
        byte[] text = (stem + zipName.substring(stemEnd)).getBytes(StandardCharsets.UTF_8);
        String encoded = Base64.encodeToString(text, Base64.URL_SAFE | Base64.NO_WRAP | Base64.NO_PADDING);
        return "~" + encoded;
    }

    private static void requireZipEnvelope(File file) throws IOException
    {
        // 检查 ZIP 是否有可读的目录，备份内容和版本由 PlayerArchive 预览校验。
        try (ZipFile zip = new ZipFile(file))
        {
            if (zip.size() == 0)
                throw new IOException("ZIP 没有文件目录");
        }
    }

    private static void requireSize(long size) throws IOException
    {
        if (size <= 0 || size > MAX_ZIP_BYTES)
            throw new IOException("ZIP 长度超出允许范围");
    }

    private static synchronized void requireActiveCopy(SharedPreferences prefs, int request) throws IOException
    {
        if (!isCurrent(prefs, request, COPYING) || hasExpired(prefs, COPY_TIMEOUT_MS))
            throw new IOException("复制请求已失效");
    }

    @FunctionalInterface
    private interface CopyCheck
    {
        void check() throws IOException;
    }

    private static long copyBounded(InputStream in, OutputStream out, long expected, CopyCheck check) throws IOException
    {
        if (expected >= 0)
            requireSize(expected);

        byte[] buffer = new byte[64 * 1024];
        long limit = expected >= 0 ? expected : MAX_ZIP_BYTES;
        long copied = 0;
        while (true)
        {
            check.check();
            int count = in.read(buffer);
            if (count == -1)
                break;
            if (count <= 0 || count > limit - copied)
                throw new IOException("复制长度超过预期，或读取没有进展");
            check.check();
            out.write(buffer, 0, count);
            copied += count;
        }
        requireSize(copied);
        if (expected >= 0 && copied != expected)
            throw new IOException("复制提前结束");
        return copied;
    }

    private static void logFailure(Exception failure)
    {
        Log.w(TAG, "备份传输失败: " + failure.getClass().getSimpleName());
    }
}
