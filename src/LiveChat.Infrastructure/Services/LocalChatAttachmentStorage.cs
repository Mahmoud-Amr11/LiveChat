using LiveChat.Application.ChatMessages.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace LiveChat.Infrastructure.Storage
{
    public sealed class LocalChatAttachmentStorage : IChatAttachmentStorage
    {
        private const int BufferSize = 81920;

        private readonly string _rootPath;

        public LocalChatAttachmentStorage(
            IConfiguration configuration,
            IHostEnvironment environment)
        {
            var configuredPath =
                configuration["ChatAttachments:StoragePath"];

            if (string.IsNullOrWhiteSpace(configuredPath))
            {
                configuredPath = Path.Combine(
                    "App_Data",
                    "ChatAttachments");
            }

            _rootPath = Path.IsPathRooted(configuredPath)
                ? Path.GetFullPath(configuredPath)
                : Path.GetFullPath(
                    Path.Combine(
                        environment.ContentRootPath,
                        configuredPath));
        }

        public async Task<string> SaveAsync(
            Stream content,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(content);

            if (!content.CanRead)
            {
                throw new ArgumentException(
                    "The provided stream cannot be read.",
                    nameof(content));
            }

            Directory.CreateDirectory(_rootPath);

            var storageKey = Guid.NewGuid().ToString("N");
            var filePath = GetFilePath(storageKey);

            try
            {
                await using var fileStream = new FileStream(
                    filePath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    BufferSize,
                    FileOptions.Asynchronous |
                    FileOptions.SequentialScan);

                await content.CopyToAsync(
                    fileStream,
                    cancellationToken);

                await fileStream.FlushAsync(cancellationToken);

                return storageKey;
            }
            catch
            {
                try
                {
                    if (File.Exists(filePath))
                    {
                        File.Delete(filePath);
                    }
                }
                catch
                {
                }

                throw;
            }
        }

        public Task<Stream?> OpenReadAsync(
            string storageKey,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var filePath = GetFilePath(storageKey);

            if (!File.Exists(filePath))
            {
                return Task.FromResult<Stream?>(null);
            }

            Stream stream = new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                BufferSize,
                FileOptions.Asynchronous |
                FileOptions.SequentialScan);

            return Task.FromResult<Stream?>(stream);
        }

        public Task DeleteAsync(
            string storageKey,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var filePath = GetFilePath(storageKey);

            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }

            return Task.CompletedTask;
        }

        private string GetFilePath(string storageKey)
        {
            if (!Guid.TryParseExact(storageKey, "N", out var parsedKey))
            {
                throw new ArgumentException(
                    "Invalid attachment storage key.",
                    nameof(storageKey));
            }

            return Path.Combine(
                _rootPath,
                parsedKey.ToString("N"));
        }
    }
}