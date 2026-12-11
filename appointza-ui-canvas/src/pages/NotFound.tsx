import { Link, useLocation } from "react-router-dom";
import { Seo } from "@/components/Seo";

const NotFound = () => {
  const location = useLocation();

  return (
    <div className="flex min-h-screen items-center justify-center bg-[#f5f7f9]">
      <Seo title="Page not found" description="This page does not exist." noindex />
      <div className="px-4 text-center">
        <h1 className="mb-2 text-2xl font-semibold text-[#1a1a1a]">Page not found</h1>
        <p className="mb-4 text-sm text-[#5b6572]">
          <span className="font-mono text-[#9aa3af]">{location.pathname}</span> is not a valid Appointza page.
        </p>
        <Link to="/" className="text-sm font-medium text-[#2a5af5] hover:underline">
          Back to home
        </Link>
      </div>
    </div>
  );
};

export default NotFound;
