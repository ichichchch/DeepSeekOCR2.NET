import argparse
import inspect


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--model", required=True)
    parser.add_argument("--out", required=True)
    args = parser.parse_args()

    from huggingface_hub import snapshot_download

    kwargs = {"repo_id": args.model, "local_dir": args.out}

    # huggingface_hub 1.0 dropped both arguments; older releases still accept them.
    # Since 0.23 local_dir always materializes real files instead of symlinks.
    supported = inspect.signature(snapshot_download).parameters
    if "local_dir_use_symlinks" in supported:
        kwargs["local_dir_use_symlinks"] = False
    if "resume_download" in supported:
        kwargs["resume_download"] = True

    snapshot_download(**kwargs)


if __name__ == "__main__":
    main()
